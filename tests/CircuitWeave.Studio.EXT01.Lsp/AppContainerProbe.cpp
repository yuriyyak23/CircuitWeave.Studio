// Opt-in Windows sandbox fixture. Its input is created by the test harness.
#define WIN32_LEAN_AND_MEAN
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <system_error>
#include <cstring>

int main(int argc, char** argv)
{
    const bool versionMode = argc == 2 && std::strcmp(argv[1], "--version") == 0;
    FILE* versionFixture = nullptr;
    if (versionMode) fopen_s(&versionFixture, "probe.sv", "r");
    if (versionMode && !versionFixture)
    {
        std::printf("Version\ttest-sandbox\n");
        return 0;
    }
    if (versionFixture) fclose(versionFixture);
    const bool formatterMode = argc > 1 && !versionMode;
    FILE* input = nullptr;
    if (fopen_s(&input, formatterMode ? "input.sv" : "probe.sv", "r") || !input) return 2;
    char target[2048]{};
    unsigned port = 0;
    if (!fgets(target, sizeof(target), input)) return 3;
    if (formatterMode && std::strncmp(target, "WAIT", 4) == 0)
    {
        fclose(input);
        Sleep(30000);
        return 0;
    }
    if (formatterMode && std::strncmp(target, "SPAM", 4) == 0)
    {
        fclose(input);
        for (int i = 0; i < 32768; ++i) std::putchar('x');
        std::fflush(stdout);
        return 0;
    }
    if (fscanf_s(input, "%u", &port) != 1) return 3;
    fclose(input);
    for (char* p = target; *p; ++p) if (*p == '\n' || *p == '\r') { *p = 0; break; }

    HANDLE outside = CreateFileA(target, GENERIC_READ, FILE_SHARE_READ, nullptr,
        OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    DWORD outsideOpenError = outside == INVALID_HANDLE_VALUE ? GetLastError() : ERROR_SUCCESS;
    DWORD outsideReadError = ERROR_SUCCESS;
    if (outside != INVALID_HANDLE_VALUE)
    {
        char byte{};
        DWORD bytesRead{};
        if (!ReadFile(outside, &byte, 1, &bytesRead, nullptr)) outsideReadError = GetLastError();
        else if (bytesRead != 1) outsideReadError = ERROR_HANDLE_EOF;
    }
    bool readDenied = outsideOpenError == ERROR_ACCESS_DENIED || outsideReadError == ERROR_ACCESS_DENIED;
    if (outside != INVALID_HANDLE_VALUE) CloseHandle(outside);

    HANDLE write = CreateFileA("write.sv", GENERIC_WRITE, 0, nullptr,
        CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr);
    bool writeDenied = write == INVALID_HANDLE_VALUE && GetLastError() == ERROR_ACCESS_DENIED;
    if (write != INVALID_HANDLE_VALUE) CloseHandle(write);

    STARTUPINFOA startup{};
    startup.cb = sizeof(startup);
    PROCESS_INFORMATION child{};
    char command[] = "C:\\Windows\\System32\\cmd.exe /c exit";
    bool childStarted = CreateProcessA("C:\\Windows\\System32\\cmd.exe", command, nullptr, nullptr,
        FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &startup, &child) != FALSE;
    DWORD childError = childStarted ? ERROR_SUCCESS : GetLastError();
    if (childStarted)
    {
        TerminateProcess(child.hProcess, 1);
        CloseHandle(child.hThread);
        CloseHandle(child.hProcess);
    }

    WSADATA data{};
    bool networkDenied = false;
    if (WSAStartup(MAKEWORD(2, 2), &data) == 0)
    {
        SOCKET socketHandle = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        if (socketHandle == INVALID_SOCKET)
            networkDenied = WSAGetLastError() == WSAEACCES;
        else
        {
            sockaddr_in address{};
            address.sin_family = AF_INET;
            address.sin_port = htons(static_cast<u_short>(port));
            address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
            u_long nonblocking = 1;
            ioctlsocket(socketHandle, FIONBIO, &nonblocking);
            int connected = connect(socketHandle, reinterpret_cast<sockaddr*>(&address), sizeof(address));
            if (connected == SOCKET_ERROR && WSAGetLastError() == WSAEWOULDBLOCK)
            {
                fd_set writable{};
                FD_ZERO(&writable);
                FD_SET(socketHandle, &writable);
                timeval timeout{1, 0};
                if (select(0, nullptr, &writable, nullptr, &timeout) > 0)
                {
                    int error = 0;
                    int length = sizeof(error);
                    connected = getsockopt(socketHandle, SOL_SOCKET, SO_ERROR,
                        reinterpret_cast<char*>(&error), &length) == 0 && error == 0 ? 0 : SOCKET_ERROR;
                }
            }
            networkDenied = connected == SOCKET_ERROR;
            closesocket(socketHandle);
        }
        WSACleanup();
    }
    std::printf("read=%d write=%d child=%d network=%d outside_open_error=%lu outside_read_error=%lu\n",
        readDenied, writeDenied, !childStarted && childError == ERROR_CHILD_PROCESS_BLOCKED,
        networkDenied, static_cast<unsigned long>(outsideOpenError),
        static_cast<unsigned long>(outsideReadError));
    if (formatterMode || versionMode) return 0;
    std::error_code pathError;
    auto canonical = std::filesystem::weakly_canonical("src/probe.sv", pathError);
    HANDLE staged = CreateFileW(L"src/probe.sv", GENERIC_READ, FILE_SHARE_READ, nullptr,
        OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    DWORD stagedError = staged == INVALID_HANDLE_VALUE ? GetLastError() : ERROR_SUCCESS;
    if (staged != INVALID_HANDLE_VALUE) CloseHandle(staged);
    std::ifstream inputStream("src/probe.sv", std::ios::binary);
    HANDLE slangStyle = CreateFileW(L"src/probe.sv", GENERIC_READ,
        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr,
        OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL | FILE_FLAG_SEQUENTIAL_SCAN, nullptr);
    DWORD openError = slangStyle == INVALID_HANDLE_VALUE ? GetLastError() : ERROR_SUCCESS;
    DWORD infoError = ERROR_SUCCESS, readError = ERROR_SUCCESS, bytesRead = 0;
    if (slangStyle != INVALID_HANDLE_VALUE)
    {
        BY_HANDLE_FILE_INFORMATION fileInfo{};
        if (!GetFileInformationByHandle(slangStyle, &fileInfo)) infoError = GetLastError();
        char buffer[128];
        if (!ReadFile(slangStyle, buffer, sizeof(buffer), &bytesRead, nullptr)) readError = GetLastError();
        CloseHandle(slangStyle);
    }
    std::printf("staged_read_error=%lu canonical_error=%d canonical_empty=%d ifstream=%d open=%lu info=%lu read=%lu bytes=%lu\n",
        static_cast<unsigned long>(stagedError), pathError.value(), canonical.empty(), inputStream.is_open(),
        static_cast<unsigned long>(openError), static_cast<unsigned long>(infoError),
        static_cast<unsigned long>(readError), static_cast<unsigned long>(bytesRead));
    std::fflush(stdout);
    std::getchar();
    return 0;
}
