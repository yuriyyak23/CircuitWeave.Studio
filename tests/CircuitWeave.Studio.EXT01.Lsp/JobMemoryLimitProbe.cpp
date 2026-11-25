// Test-only memory allocation fixture for the shared Windows AppContainer runner.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cwchar>
#include <cstdio>
#include <cstdlib>
#include <cstring>

int wmain(int argc, wchar_t** argv)
{
    if (argc == 3 && std::wcscmp(argv[1], L"--temp-write") == 0)
    {
        wchar_t* end = nullptr;
        const unsigned long long requested = std::wcstoull(argv[2], &end, 10);
        if (!end || *end || requested < 1 || requested > 256ULL * 1024 * 1024) return 13;
        wchar_t temp[MAX_PATH] = {};
        if (!GetEnvironmentVariableW(L"TEMP", temp, MAX_PATH)) return 14;
        char tempUtf8[MAX_PATH] = {};
        WideCharToMultiByte(CP_UTF8, 0, temp, -1, tempUtf8, MAX_PATH, nullptr, nullptr);
        std::printf("temp_path=%s\\n", tempUtf8);
        std::fflush(stdout);
        wchar_t path[MAX_PATH] = {};
        if (swprintf_s(path, L"%s\\quota-probe.bin", temp) < 0) return 15;
        HANDLE file = CreateFileW(path, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
            FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file == INVALID_HANDLE_VALUE)
        {
            std::printf("temp_open_failed=%lu\\n", static_cast<unsigned long>(GetLastError()));
            return 16;
        }
        char block[64 * 1024] = {};
        unsigned long long written = 0;
        while (written < requested)
        {
            DWORD amount = static_cast<DWORD>((requested - written) < sizeof(block) ?
                (requested - written) : sizeof(block));
            DWORD actual = 0;
            if (!WriteFile(file, block, amount, &actual, nullptr) || actual != amount)
            {
                CloseHandle(file);
                return 17;
            }
            written += actual;
            Sleep(2);
        }
        CloseHandle(file);
        std::printf("temp_write_succeeded=%llu\n", written);
        return 44;
    }
    if (argc == 2 && std::wcscmp(argv[1], L"--wait") == 0)
    {
        std::puts("waiting");
        std::fflush(stdout);
        Sleep(30000);
        return 0;
    }
    if (argc == 2 && std::wcscmp(argv[1], L"--spam") == 0)
    {
        for (int i = 0; i < 32768; ++i) std::putchar('x');
        std::fflush(stdout);
        return 0;
    }
    if (argc != 3 || std::wcscmp(argv[1], L"--allocate") != 0) return 10;
    wchar_t* end = nullptr;
    const unsigned long long requested = std::wcstoull(argv[2], &end, 10);
    if (!end || *end || requested < 1024 * 1024 || requested > 512ULL * 1024 * 1024) return 11;

    void* memory = VirtualAlloc(nullptr, static_cast<SIZE_T>(requested),
        MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    if (!memory)
    {
        const DWORD error = GetLastError();
        std::printf("allocation_refused=%lu\n", static_cast<unsigned long>(error));
        return error == ERROR_NOT_ENOUGH_MEMORY || error == ERROR_COMMITMENT_LIMIT ||
            error == ERROR_NOT_ENOUGH_QUOTA ? 43 : 12;
    }

    std::memset(memory, 0x5A, static_cast<size_t>(requested));
    std::printf("allocation_succeeded=%llu\n", requested);
    std::fflush(stdout);
    VirtualFree(memory, 0, MEM_RELEASE);
    return 42;
}
