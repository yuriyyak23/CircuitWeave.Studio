#r "source/emu8080.Core/bin/Release/net11.0/emu8080.Core.dll"

open System
open System.Collections.Generic
open System.Globalization
open System.IO
open System.Security.Cryptography
open System.Text.Json

// The pinned disk-ROM production trace has 1,600 retirement rows; retain it with bounded headroom.
let maximumManagedRecordedRetirements = 2048

let arguments = fsi.CommandLineArgs
if arguments.Length <> 8 && arguments.Length <> 10 && arguments.Length <> 15 then
    failwith "Usage: Run-Actual8080-Clocked.fsx <rom> <sha256> <max-edges> <load-address> <initial-pc> <port-reads-json-or--> <port-reads-sha256-or--> [clocked|managed <max-steps> [initial-af initial-bc initial-de initial-hl initial-sp]]"

let romPath = arguments[1]
let expectedSha256 = arguments[2].ToLowerInvariant()
let maxEdges = Int32.Parse(arguments[3], CultureInfo.InvariantCulture)
let loadAddress = UInt16.Parse(arguments[4], CultureInfo.InvariantCulture)
let initialPc = UInt16.Parse(arguments[5], CultureInfo.InvariantCulture)
let portReadsPath = arguments[6]
let expectedPortReadsSha256 = arguments[7].ToLowerInvariant()
let executionModel = if arguments.Length >= 10 then arguments[8].ToLowerInvariant() else "clocked"
let maxSteps = if arguments.Length >= 10 then Int32.Parse(arguments[9], CultureInfo.InvariantCulture) else 0
let initialAf, initialBc, initialDe, initialHl, initialSp =
    if arguments.Length = 15 then
        UInt16.Parse(arguments[10], CultureInfo.InvariantCulture),
        UInt16.Parse(arguments[11], CultureInfo.InvariantCulture),
        UInt16.Parse(arguments[12], CultureInfo.InvariantCulture),
        UInt16.Parse(arguments[13], CultureInfo.InvariantCulture),
        UInt16.Parse(arguments[14], CultureInfo.InvariantCulture)
    else 0us, 0us, 0us, 0us, 0us

if maxEdges < 1 || maxEdges > emu8080.Core.ClockedCpuExecution.MaximumEdges then
    failwith "MaxEdges is outside the production runner limit."

let rom = File.ReadAllBytes(romPath)
if rom.Length < 1 || rom.Length > 65536 - int loadAddress then
    failwith "ROM must fit in the 64 KiB address space at LoadAddress."

let actualSha256 = Convert.ToHexString(SHA256.HashData(rom)).ToLowerInvariant()
if actualSha256 <> expectedSha256 then
    failwith "ROM SHA-256 mismatch."

let portReads =
    if portReadsPath = "-" then
        if expectedPortReadsSha256 <> "-" then failwith "Port read trace path and SHA-256 must be supplied together."
        None
    else
        if expectedPortReadsSha256.Length <> 64 || (expectedPortReadsSha256 |> Seq.exists (fun c -> not (Uri.IsHexDigit c))) then
            failwith "Port read trace SHA-256 is malformed."
        let traceBytes = File.ReadAllBytes(portReadsPath)
        let actualTraceSha256 = Convert.ToHexString(SHA256.HashData(traceBytes)).ToLowerInvariant()
        if actualTraceSha256 <> expectedPortReadsSha256 then failwith "Port read trace SHA-256 mismatch."
        use document = JsonDocument.Parse(traceBytes)
        let root = document.RootElement
        if root.ValueKind <> JsonValueKind.Array then failwith "Port read trace must be a JSON array."
        if root.GetArrayLength() > maxEdges then failwith "Port read trace exceeds the edge budget."
        let parsed = ResizeArray<emu8080.Core.ClockedCpuExecution.PortRead>(root.GetArrayLength())
        for row in root.EnumerateArray() do
            if row.ValueKind <> JsonValueKind.Array || row.GetArrayLength() <> 3 then
                failwith "Each port read entry must contain source index, port and value."
            let sourceIndex = row[0].GetInt32()
            let port = row[1].GetInt32()
            let value = row[2].GetInt32()
            if sourceIndex < 0 || port < 0 || port > 255 || value < 0 || value > 255 then
                failwith "Port read trace entry is outside its byte or index range."
            parsed.Add(emu8080.Core.ClockedCpuExecution.PortRead(byte port, byte value))
        Some(parsed.ToArray())

let result =
    if executionModel = "clocked" then
        if initialAf <> 0us || initialBc <> 0us || initialDe <> 0us || initialHl <> 0us || initialSp <> 0us then
            failwith "Clocked execution does not accept a nonzero initial architectural state."
        match portReads with
        | Some reads ->
            box (emu8080.Core.ClockedCpuExecution.Run(
                rom, maxEdges, loadAddress, initialPc,
                reads :> IReadOnlyList<emu8080.Core.ClockedCpuExecution.PortRead>))
        | None -> box (emu8080.Core.ClockedCpuExecution.Run(rom, maxEdges, loadAddress, initialPc))
    elif executionModel = "managed" then
        if maxSteps < 1 || maxSteps > emu8080.Core.ClockedCpuExecution.MaximumEdges then
            failwith "MaxSteps is outside the production runner limit."

        let memory = emu8080.Core.Memory.Load(rom, int loadAddress)
        let registers = emu8080.Core.Registers()
        registers.ProgramCounter <- initialPc
        registers.A <- byte (initialAf >>> 8)
        registers.Flags.PSW <- byte initialAf
        registers.BC <- initialBc
        registers.DE <- initialDe
        registers.HL <- initialHl
        registers.StackPointer <- initialSp
        let mutable readsConsumed = 0
        let mutable readCount = 0
        let writes = ResizeArray<int array>()
        let readPort (port: byte) =
            let value =
                match portReads with
                | None -> 0xffuy
                | Some reads ->
                    if readsConsumed >= reads.Length then
                        raise (InvalidDataException("Input port response trace is exhausted."))
                    let response = reads[readsConsumed]
                    if response.Port <> port then
                        raise (InvalidDataException("Input port response trace does not match the requested port."))
                    readsConsumed <- readsConsumed + 1
                    response.Value
            readCount <- readCount + 1
            value
        let writePort (port: byte) (value: byte) =
            writes.Add([| int port; int value |])
        let bus = emu8080.Core.Bus(readPort, writePort)
        let cpu = emu8080.Core.Cpu(registers, bus)
        let rows = ResizeArray<Dictionary<string, obj>>()
        let mutable totalTStates = 0L
        let mutable stepCount = 0
        let mutable outcome = "StepBudget"
        while stepCount < maxSteps && not cpu.IsHalted do
            let pc = registers.ProgramCounter
            let opcode = memory[int pc]
            let before = [| int pc; (int registers.A <<< 8) ||| int registers.Flags.PSW;
                            int registers.BC; int registers.DE; int registers.HL; int registers.StackPointer |]
            let duration = cpu.Step(memory)
            stepCount <- stepCount + 1
            totalTStates <- totalTStates + int64 duration
            if rows.Count < maximumManagedRecordedRetirements then
                let after = [| int registers.ProgramCounter; (int registers.A <<< 8) ||| int registers.Flags.PSW;
                               int registers.BC; int registers.DE; int registers.HL; int registers.StackPointer; duration |]
                let row = Dictionary<string, obj>()
                row["index"] <- box stepCount
                row["opcode"] <- box (int opcode)
                row["before"] <- box before
                row["after"] <- box after
                row["duration"] <- box duration
                row["totalTStates"] <- box totalTStates
                row["interruptEnabled"] <- box bus.InterruptEnabled
                row["halted"] <- box cpu.IsHalted
                rows.Add(row)
        if cpu.IsHalted then outcome <- "Halted"
        let managedResult = Dictionary<string, obj>()
        managedResult["authority"] <- box "CandidateOnly"
        managedResult["executionModel"] <- box "managed-Cpu.Step"
        managedResult["outcome"] <- box outcome
        managedResult["romSha256"] <- box actualSha256
        managedResult["initialState"] <- box [| int initialPc; int initialAf; int initialBc; int initialDe; int initialHl; int initialSp |]
        managedResult["steps"] <- box stepCount
        managedResult["retirements"] <- box stepCount
        managedResult["totalTStates"] <- box totalTStates
        managedResult["portReadReplayEnabled"] <- box portReads.IsSome
        managedResult["portReadCount"] <- box readCount
        managedResult["portReadsConsumed"] <- box readsConsumed
        managedResult["portReadsRemaining"] <- box (match portReads with Some reads -> reads.Length - readsConsumed | None -> 0)
        managedResult["portWrites"] <- box (writes.ToArray())
        managedResult["firstRetirements"] <- box (rows.ToArray())
        box managedResult
    else
        failwith "ExecutionModel must be clocked or managed."
let options = JsonSerializerOptions(WriteIndented = true)
Console.WriteLine(JsonSerializer.Serialize(result, options))
