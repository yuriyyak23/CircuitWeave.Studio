// Standalone research fixture: self-child and IPv4 loopback only.
#define WIN32_LEAN_AND_MEAN
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <cstdio>
#include <cstdlib>
#include <cwchar>

int wmain(int argc, wchar_t** argv)
{
    if (argc == 2 && std::wcscmp(argv[1], L"--child") == 0) return 42;
    if (argc == 2 && std::wcscmp(argv[1], L"--wait") == 0) { Sleep(30000); return 43; }
    const bool breakaway = argc == 3 && std::wcscmp(argv[1], L"--breakaway") == 0;
    if (argc != 2 && !breakaway) return 10;
    wchar_t* end = nullptr;
    long port = std::wcstol(argv[breakaway ? 2 : 1], &end, 10);
    if (!end || *end || port < 1 || port > 65535) return 11;
    wchar_t image[32768]{};
    DWORD length = GetModuleFileNameW(nullptr, image, 32768);
    if (!length || length >= 32768) return 12;
    wchar_t command[32780]{};
    if (swprintf_s(command, L"\"%s\" --child", image) < 0) return 13;
    STARTUPINFOW startup{}; startup.cb = sizeof(startup);
    PROCESS_INFORMATION child{};
    BOOL created = CreateProcessW(image, command, nullptr, nullptr, FALSE,
        CREATE_NO_WINDOW | (breakaway ? CREATE_BREAKAWAY_FROM_JOB : 0), nullptr, nullptr, &startup, &child);
    DWORD childError = created ? 0 : GetLastError(), childExit = 0;
    if (created)
    {
        if (WaitForSingleObject(child.hProcess, 5000) != WAIT_OBJECT_0)
        { TerminateProcess(child.hProcess, 99); WaitForSingleObject(child.hProcess, 5000); childExit = 99; }
        else if (!GetExitCodeProcess(child.hProcess, &childExit)) childExit = 98;
        CloseHandle(child.hThread); CloseHandle(child.hProcess);
    }
    WSADATA data{};
    int error = WSAStartup(MAKEWORD(2, 2), &data);
    if (!error)
    {
        SOCKET sock = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        if (sock == INVALID_SOCKET) error = WSAGetLastError();
        else
        {
            sockaddr_in target{}; target.sin_family = AF_INET; target.sin_port = htons(static_cast<u_short>(port));
            target.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
            if (connect(sock, reinterpret_cast<sockaddr*>(&target), sizeof(target)) == SOCKET_ERROR)
                error = WSAGetLastError();
            closesocket(sock);
        }
        WSACleanup();
    }
    std::printf("child_error=%lu child_exit=%lu socket_error=%d\n", childError, childExit, error);
    return 0;
}
