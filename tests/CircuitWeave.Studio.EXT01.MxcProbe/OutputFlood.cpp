// Explicit opt-in synthetic fixture; no input from an opened project.
#include <cstdio>
#include <windows.h>

int main()
{
    #ifdef FLOOD_STDERR
    FILE* target = stderr;
    #else
    FILE* target = stdout;
    #endif
    for (int i = 0; i < 65536; ++i) std::fputc('x', target);
    std::fflush(target);
    Sleep(30000);
    return 0;
}
