// Research-only fixture. Reports open errors, never reads file contents.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdio>

static DWORD Open(const wchar_t* path)
{
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
        nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE) return GetLastError();
    CloseHandle(file);
    return ERROR_SUCCESS;
}

int wmain(int argc, wchar_t** argv)
{
    if (argc != 3) return 2;
    std::printf("stage_error=%lu outside_error=%lu\n", Open(argv[1]), Open(argv[2]));
    return 0;
}
