#define _GNU_SOURCE
#include <errno.h>
#include <stdio.h>
#include <string.h>
#include <sys/stat.h>
#include <sys/types.h>
#include <unistd.h>

static int valid_group_path(const char *path)
{
    static const char prefix[] = "/sys/fs/cgroup/cw-studio-";
    size_t prefix_length = sizeof(prefix) - 1;
    if (strncmp(path, prefix, prefix_length) != 0 || strlen(path) != prefix_length + 32)
        return 0;
    for (const char *p = path + prefix_length; *p != '\0'; ++p)
        if (!((*p >= '0' && *p <= '9') || (*p >= 'a' && *p <= 'f')))
            return 0;
    return 1;
}

int main(int argc, char **argv)
{
    if (argc != 3 || getuid() != 0 || !valid_group_path(argv[2])) {
        fputs("invalid cgroup directory request\n", stderr);
        return 125;
    }
    int result;
    if (strcmp(argv[1], "mkdir") == 0)
        result = mkdir(argv[2], 0755);
    else if (strcmp(argv[1], "rmdir") == 0)
        result = rmdir(argv[2]);
    else {
        fputs("unsupported cgroup directory operation\n", stderr);
        return 125;
    }
    if (result != 0) {
        fprintf(stderr, "cgroup directory operation failed: %s\n", strerror(errno));
        return 1;
    }
    return 0;
}
