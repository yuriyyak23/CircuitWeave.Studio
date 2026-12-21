#define _GNU_SOURCE
#include <errno.h>
#include <fcntl.h>
#include <grp.h>
#include <linux/capability.h>
#include <linux/prctl.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/prctl.h>
#include <sys/stat.h>
#include <sys/syscall.h>
#include <unistd.h>
#include <stdint.h>
#include <limits.h>

static int is_pinned_runtime_loader(const char *path)
{
    static const char *suffixes[] = {
        "/runtime/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
        "/runtime/yosys/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"
    };
    size_t path_length = strlen(path);
    for (size_t i = 0; i < sizeof(suffixes) / sizeof(suffixes[0]); ++i) {
        size_t suffix_length = strlen(suffixes[i]);
        if (path_length >= suffix_length &&
            strcmp(path + path_length - suffix_length, suffixes[i]) == 0)
            return 1;
    }
    return 0;
}

static int valid_source_path(const char *path)
{
    static const char *prefixes[] = { "/usr/local/", "/usr/lib/x86_64-linux-gnu/" };
    int allowed_prefix = 0;
    for (size_t i = 0; i < sizeof(prefixes) / sizeof(prefixes[0]); ++i)
        if (strncmp(path, prefixes[i], strlen(prefixes[i])) == 0) allowed_prefix = 1;
    if (!allowed_prefix || path[0] != '/' || strstr(path, "//") != NULL ||
        strstr(path, "/../") != NULL || strstr(path, "/./") != NULL) return 0;
    for (const unsigned char *p = (const unsigned char *)path; *p; ++p)
        if (!( (*p >= 'a' && *p <= 'z') || (*p >= 'A' && *p <= 'Z') ||
               (*p >= '0' && *p <= '9') || *p == '/' || *p == '.' ||
               *p == '_' || *p == '+' || *p == '-' )) return 0;
    return 1;
}

typedef struct { uint32_t state[8]; uint64_t bits; unsigned char block[64]; size_t used; } Sha256;
static const uint32_t sha_k[64] = {
    0x428a2f98,0x71374491,0xb5c0fbcf,0xe9b5dba5,0x3956c25b,0x59f111f1,0x923f82a4,0xab1c5ed5,
    0xd807aa98,0x12835b01,0x243185be,0x550c7dc3,0x72be5d74,0x80deb1fe,0x9bdc06a7,0xc19bf174,
    0xe49b69c1,0xefbe4786,0x0fc19dc6,0x240ca1cc,0x2de92c6f,0x4a7484aa,0x5cb0a9dc,0x76f988da,
    0x983e5152,0xa831c66d,0xb00327c8,0xbf597fc7,0xc6e00bf3,0xd5a79147,0x06ca6351,0x14292967,
    0x27b70a85,0x2e1b2138,0x4d2c6dfc,0x53380d13,0x650a7354,0x766a0abb,0x81c2c92e,0x92722c85,
    0xa2bfe8a1,0xa81a664b,0xc24b8b70,0xc76c51a3,0xd192e819,0xd6990624,0xf40e3585,0x106aa070,
    0x19a4c116,0x1e376c08,0x2748774c,0x34b0bcb5,0x391c0cb3,0x4ed8aa4a,0x5b9cca4f,0x682e6ff3,
    0x748f82ee,0x78a5636f,0x84c87814,0x8cc70208,0x90befffa,0xa4506ceb,0xbef9a3f7,0xc67178f2
};
static uint32_t rr(uint32_t x, unsigned n) { return (x >> n) | (x << (32 - n)); }
static void sha_transform(Sha256 *c, const unsigned char *b)
{
    uint32_t w[64], a, d, e, f, g, h, x, y, t1, t2;
    for (int i=0;i<16;i++) w[i]=((uint32_t)b[i*4]<<24)|((uint32_t)b[i*4+1]<<16)|((uint32_t)b[i*4+2]<<8)|b[i*4+3];
    for (int i=16;i<64;i++) { x=rr(w[i-15],7)^rr(w[i-15],18)^(w[i-15]>>3); y=rr(w[i-2],17)^rr(w[i-2],19)^(w[i-2]>>10); w[i]=w[i-16]+x+w[i-7]+y; }
    a=c->state[0]; x=c->state[1]; y=c->state[2]; d=c->state[3]; e=c->state[4]; f=c->state[5]; g=c->state[6]; h=c->state[7];
    for (int i=0;i<64;i++) { t1=h+(rr(e,6)^rr(e,11)^rr(e,25))+((e&f)^(~e&g))+sha_k[i]+w[i]; t2=(rr(a,2)^rr(a,13)^rr(a,22))+((a&x)^(a&y)^(x&y)); h=g; g=f; f=e; e=d+t1; d=y; y=x; x=a; a=t1+t2; }
    c->state[0]+=a;c->state[1]+=x;c->state[2]+=y;c->state[3]+=d;c->state[4]+=e;c->state[5]+=f;c->state[6]+=g;c->state[7]+=h;
}
static void sha_init(Sha256 *c)
{
    uint32_t init[8]={0x6a09e667,0xbb67ae85,0x3c6ef372,0xa54ff53a,0x510e527f,0x9b05688c,0x1f83d9ab,0x5be0cd19};
    memcpy(c->state,init,sizeof(init));c->bits=0;c->used=0;
}
static void sha_update(Sha256 *c, const unsigned char *data, size_t length)
{
    c->bits += (uint64_t)length * 8;
    while(length) { size_t take=64-c->used; if(take>length)take=length;memcpy(c->block+c->used,data,take);c->used+=take;data+=take;length-=take;if(c->used==64){sha_transform(c,c->block);c->used=0;} }
}
static void sha_final(Sha256 *c, unsigned char out[32])
{
    uint64_t bits=c->bits;c->block[c->used++]=0x80;
    if(c->used>56){while(c->used<64)c->block[c->used++]=0;sha_transform(c,c->block);c->used=0;}
    while(c->used<56)c->block[c->used++]=0;
    for(int i=7;i>=0;i--) c->block[c->used++]=(unsigned char)(bits>>(i*8));
    sha_transform(c,c->block);
    for(int i=0;i<8;i++){out[i*4]=(unsigned char)(c->state[i]>>24);out[i*4+1]=(unsigned char)(c->state[i]>>16);out[i*4+2]=(unsigned char)(c->state[i]>>8);out[i*4+3]=(unsigned char)c->state[i];}
}
static int expected_sha_matches(const unsigned char digest[32], const char *hex)
{
    static const char digits[]="0123456789abcdef";
    if(strlen(hex)!=64)return 0;
    for(int i=0;i<32;i++){unsigned char a=(unsigned char)hex[i*2],b=(unsigned char)hex[i*2+1];if(a>='A'&&a<='F')a=(unsigned char)(a-'A'+'a');if(b>='A'&&b<='F')b=(unsigned char)(b-'A'+'a');if(a!=digits[digest[i]>>4]||b!=digits[digest[i]&15])return 0;}
    return 1;
}
static int verify_open_file(int fd, const char *path, const char *expected)
{
    char resolved[PATH_MAX]; struct stat opened, target; unsigned char buffer[65536], digest[32]; Sha256 sha; ssize_t n;
    if(realpath(path,resolved)==NULL||!valid_source_path(resolved)||fstat(fd,&opened)!=0||
        stat(resolved,&target)!=0||opened.st_dev!=target.st_dev||opened.st_ino!=target.st_ino||
        !S_ISREG(opened.st_mode)||opened.st_uid!=0||(opened.st_mode&(S_IWGRP|S_IWOTH))!=0||opened.st_size<1||opened.st_size>134217728)
        return 0;
    if(lseek(fd,0,SEEK_SET)<0)return 0;
    sha_init(&sha);
    while((n=read(fd,buffer,sizeof(buffer)))>0)sha_update(&sha,buffer,(size_t)n);
    if(n<0)return 0;
    sha_final(&sha,digest);
    return expected_sha_matches(digest,expected)&&lseek(fd,0,SEEK_SET)>=0;
}

static int shared_object_name(const char *path)
{
    const char *name = strrchr(path, '/');
    name = name == NULL ? path : name + 1;
    const char *suffix = strstr(name, ".so");
    if (suffix == NULL) return 0;
    suffix += 3;
    while (*suffix != '\0') {
        if ((*suffix < '0' || *suffix > '9') && *suffix != '.') return 0;
        ++suffix;
    }
    return 1;
}

static const char *file_mode(const char *path)
{
    return strcmp(path, "/usr/local/bin/cw-firtool-1.160.0") == 0 ? "0755" : "0444";
}

int main(int argc, char **argv)
{
    int delivery = argc >= 3 && strcmp(argv[2], "--bind-data-stdin-delivery-v1") == 0;
    int live_claim = argc >= 3 && strcmp(argv[2], "--bind-data-stdin-delivery-v2") == 0;
    if (argc < 10 || getuid() != 0 || strcmp(argv[1], "exec-openroad-loader-bind-data") != 0 ||
        (!delivery && !live_claim && strcmp(argv[2], "--bind-data-stdin") != 0)) {
        fputs("invalid bind-data launcher request\n", stderr);
        return 125;
    }

    char *end = NULL;
    long count = strtol(argv[3], &end, 10);
    if (end == argv[3] || *end != '\0' || count < 1 || count > 256) {
        fputs("invalid bind-data source count\n", stderr);
        return 125;
    }
    int separator = 4;
    if (separator + 1 >= argc || strcmp(argv[separator], "--") != 0 ||
        !is_pinned_runtime_loader(argv[separator + 1]) || argc - (separator + 1) < 5) {
        fputs("invalid bind-data launcher argument boundary\n", stderr);
        return 125;
    }
    // Avoid reading ahead into the live protocol before the sandbox exec.
    if (live_claim) {
        struct stat channel;
        if (fstat(STDIN_FILENO, &channel) != 0 || !S_ISFIFO(channel.st_mode) ||
            setvbuf(stdin, NULL, _IONBF, 0) != 0) return 125;
    }
    char paths[256][PATH_MAX], hashes[256][65], line[PATH_MAX + 66];
    for (int i = 0; i < (int)count; ++i) {
        if (fgets(line, sizeof(line), stdin) == NULL) return 125;
        char *space = strchr(line, ' '), *newline = strchr(line, '\n');
        if (space == NULL || newline == NULL || newline[1] != '\0' ||
            (size_t)(newline - space - 1) != 64 || (size_t)(space - line) >= PATH_MAX)
            return 125;
        *space = '\0'; *newline = '\0';
        strcpy(paths[i], line); strcpy(hashes[i], space + 1);
    }
    if (!delivery && !live_claim && (fgetc(stdin) != EOF || ferror(stdin))) return 125;

    struct __user_cap_header_struct header = { .version = _LINUX_CAPABILITY_VERSION_3, .pid = 0 };
    struct __user_cap_data_struct capabilities[2] = {{0}};
    if (prctl(PR_SET_NO_NEW_PRIVS, 1, 0, 0, 0) != 0) return 126;
    for (int capability = 0; capability < 64; ++capability) {
        if (capability == CAP_SETGID || capability == CAP_SETUID) continue;
        (void)prctl(PR_CAPBSET_DROP, capability, 0, 0, 0);
    }
    if (prctl(PR_CAP_AMBIENT, PR_CAP_AMBIENT_CLEAR_ALL, 0, 0, 0) != 0 ||
        setgroups(0, NULL) != 0 || setresgid(65534, 65534, 65534) != 0 ||
        setresuid(65534, 65534, 65534) != 0 || syscall(SYS_capset, &header, capabilities) != 0) {
        fprintf(stderr, "cannot drop launcher privileges: %s\n", strerror(errno));
        return 126;
    }

    for (int i = 0; i < (int)count; ++i) {
        const char *path = paths[i];
        const char *sha = hashes[i];
        if (!valid_source_path(path)) {
            fputs("bind-data source is outside the fixed CIRCT runtime paths\n", stderr);
            return 125;
        }
        int source = open(path, O_RDONLY | O_CLOEXEC);
        if (source < 0) {
            fprintf(stderr, "cannot open pinned bind-data source: %s\n", strerror(errno));
            return 126;
        }
        struct stat info;
        if (fstat(source, &info) != 0 || !verify_open_file(source, path, sha)) {
            close(source);
            fputs("bind-data source is not a bounded regular file\n", stderr);
            return 125;
        }
        // Leave low descriptors free for the pinned ELF loader that starts bubblewrap.
        int target = 256 + i;
        if (dup2(source, target) < 0 || fcntl(target, F_SETFD, 0) < 0) {
            close(source);
            fprintf(stderr, "cannot preserve bind-data descriptor: %s\n", strerror(errno));
            return 126;
        }
        if (source != target) close(source);
    }

    int first_bind = -1;
    for (int i = separator + 5; i < argc; ++i) {
        if (strcmp(argv[i], "--ro-bind") == 0) { first_bind = i; break; }
    }
    if (first_bind < separator + 5) {
        fputs("bubblewrap read-only bind insertion point is missing\n", stderr);
        return 125;
    }

    size_t extra_count = (size_t)count * 6;
    size_t original_count = (size_t)(argc - (separator + 1));
    char **exec_args = calloc(original_count + extra_count + 1, sizeof(char *));
    char descriptors[256][16];
    char targets[256][PATH_MAX];
    if (exec_args == NULL) return 126;
    size_t output = 0;
    for (int i = separator + 1; i < first_bind; ++i) exec_args[output++] = argv[i];
    for (int i = 0; i < (int)count; ++i) {
        int duplicate_count = 0;
        for (int j = 0; j < i; ++j)
            if (strcmp(paths[i], paths[j]) == 0) ++duplicate_count;
        if (duplicate_count > 1 || (duplicate_count == 1 && !shared_object_name(paths[i]))) {
            fputs("duplicate bind-data path is not a shared-library alias\n", stderr);
            free(exec_args);
            return 125;
        }
        if (duplicate_count == 1) {
            const char *name = strrchr(paths[i], '/');
            name = name == NULL ? paths[i] : name + 1;
            int written = snprintf(targets[i], sizeof(targets[i]), "/usr/local/lib/%s", name);
            if (written < 0 || (size_t)written >= sizeof(targets[i])) {
                free(exec_args);
                return 125;
            }
        } else {
            int written = snprintf(targets[i], sizeof(targets[i]), "%s", paths[i]);
            if (written < 0 || (size_t)written >= sizeof(targets[i])) {
                free(exec_args);
                return 125;
            }
        }
        int fd_written = snprintf(descriptors[i], sizeof(descriptors[i]), "%d", 256 + i);
        if (fd_written < 0 || (size_t)fd_written >= sizeof(descriptors[i])) {
            free(exec_args);
            return 125;
        }
        exec_args[output++] = "--file";
        exec_args[output++] = descriptors[i];
        exec_args[output++] = targets[i];
        exec_args[output++] = "--chmod";
        exec_args[output++] = (char *)file_mode(targets[i]);
        exec_args[output++] = targets[i];
    }
    for (int i = first_bind; i < argc; ++i) exec_args[output++] = argv[i];
    exec_args[output] = NULL;
    if (delivery) {
        int channel[2];
        if (pipe2(channel, O_CLOEXEC) != 0) return 126;
        // Consume the secret only after all descriptor and privilege checks.
        unsigned char key[32] = {0};
        if (fread(key, 1, sizeof(key), stdin) != sizeof(key) ||
            fgetc(stdin) != EOF || ferror(stdin)) {
            explicit_bzero(key, sizeof(key));
            return 125;
        }
        ssize_t written = write(channel[1], key, sizeof(key));
        explicit_bzero(key, sizeof(key));
        if (close(channel[1]) != 0 || written != (ssize_t)sizeof(key) ||
            dup2(channel[0], STDIN_FILENO) < 0) return 126;
        close(channel[0]);
    }
    execv(exec_args[0], exec_args);
    fprintf(stderr, "cannot exec the pinned bubblewrap loader: %s\n", strerror(errno));
    free(exec_args);
    return 127;
}
