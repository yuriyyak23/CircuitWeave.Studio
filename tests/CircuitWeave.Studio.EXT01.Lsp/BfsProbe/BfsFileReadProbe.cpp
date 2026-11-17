#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cwchar>
#include <string>

static DWORD ReadOne(const wchar_t* path, DWORD& readError)
{
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
        nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE) return GetLastError();
    char byte{};
    DWORD count{};
    if (!ReadFile(file, &byte, 1, &count, nullptr)) readError = GetLastError();
    else if (count != 1) readError = ERROR_HANDLE_EOF;
    CloseHandle(file);
    return ERROR_SUCCESS;
}

static DWORD OpenForWriteProbe(const wchar_t* path)
{
    // Request a write-capable handle but never write bytes or truncate the file.
    HANDLE file = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
        nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE) return GetLastError();
    CloseHandle(file);
    return ERROR_SUCCESS;
}

int wmain(int argc, wchar_t** argv)
{
    // --probe <system-file> <AAP-only-file> <stage-file> <output-report>
    if (argc != 6 || std::wcscmp(argv[1], L"--probe") != 0) return 64;
    DWORD systemReadError = ERROR_SUCCESS;
    DWORD aapReadError = ERROR_SUCCESS;
    DWORD stageReadError = ERROR_SUCCESS;
    DWORD stageWriteOpenError = OpenForWriteProbe(argv[4]);
    DWORD systemOpenError = ReadOne(argv[2], systemReadError);
    DWORD aapOpenError = ReadOne(argv[3], aapReadError);
    DWORD stageOpenError = ReadOne(argv[4], stageReadError);
    wchar_t report[512]{};
    int length = swprintf_s(report, L"system_open=%lu system_read=%lu aap_open=%lu aap_read=%lu stage_open=%lu stage_read=%lu stage_write_open=%lu\n",
        systemOpenError, systemReadError, aapOpenError, aapReadError, stageOpenError, stageReadError, stageWriteOpenError);
    if (length <= 0) return 65;
    HANDLE output = CreateFileW(argv[5], GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS,
        FILE_ATTRIBUTE_NORMAL, nullptr);
    if (output == INVALID_HANDLE_VALUE) return 66;
    DWORD written{};
    BOOL saved = WriteFile(output, report, static_cast<DWORD>(length * sizeof(wchar_t)), &written, nullptr);
    CloseHandle(output);
    if (!saved || written != static_cast<DWORD>(length * sizeof(wchar_t))) return 67;
    return 42;
}
