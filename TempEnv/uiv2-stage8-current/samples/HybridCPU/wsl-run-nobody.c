#define _GNU_SOURCE
#include <errno.h>
#include <grp.h>
#include <linux/capability.h>
#include <linux/prctl.h>
#include <stdio.h>
#include <string.h>
#include <sys/prctl.h>
#include <sys/syscall.h>
#include <unistd.h>

static int is_pinned_runtime_loader(const char *path)
{
    static const char *suffixes[] = {
        "/runtime/openroad/lib64/ld-linux-x86-64.so.2",
        "/runtime/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
        "/runtime/yosys/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
        "/sandbox-runtime/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"
    };
    size_t path_length = strlen(path), suffix_length;
    if (path[0] != '/') return 0;
    for (size_t i = 0; i < sizeof(suffixes) / sizeof(suffixes[0]); ++i) {
        suffix_length = strlen(suffixes[i]);
        if (path_length >= suffix_length &&
            strcmp(path + path_length - suffix_length, suffixes[i]) == 0)
            return 1;
    }
    return 0;
}

int main(int argc, char **argv)
{
    if (argc < 6 || getuid() != 0 || strcmp(argv[1], "exec-openroad-loader") != 0 ||
        !is_pinned_runtime_loader(argv[2])) {
        fputs("invalid unprivileged launcher request\n", stderr);
        return 125;
    }

    struct __user_cap_header_struct header = {
        .version = _LINUX_CAPABILITY_VERSION_3,
        .pid = 0
    };
    struct __user_cap_data_struct capabilities[2] = {{0}};
    if (prctl(PR_SET_NO_NEW_PRIVS, 1, 0, 0, 0) != 0) {
        fprintf(stderr, "cannot clear capabilities/no-new-privileges: %s\n", strerror(errno));
        return 126;
    }
    for (int capability = 0; capability < 64; ++capability) {
        if (capability == CAP_SETGID || capability == CAP_SETUID) continue;
        (void)prctl(PR_CAPBSET_DROP, capability, 0, 0, 0);
    }
    if (prctl(PR_CAP_AMBIENT, PR_CAP_AMBIENT_CLEAR_ALL, 0, 0, 0) != 0 ||
        setgroups(0, NULL) != 0 || setresgid(65534, 65534, 65534) != 0 ||
        setresuid(65534, 65534, 65534) != 0 ||
        syscall(SYS_capset, &header, capabilities) != 0) {
        fprintf(stderr, "cannot clear privileges or drop uid/gid: %s\n", strerror(errno));
        return 126;
    }

    execv(argv[2], &argv[2]);
    fprintf(stderr, "cannot exec pinned bubblewrap: %s\n", strerror(errno));
    return 127;
}
