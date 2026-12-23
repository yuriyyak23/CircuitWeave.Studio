namespace emu8080.Core
{
    public class Bus
    {
        private readonly System.Func<byte, byte>? readPort;
        private readonly System.Action<byte, byte>? writePort;

        public Bus() : this(null, null)
        {
        }

        public Bus(System.Func<byte, byte>? readPort, System.Action<byte, byte>? writePort)
        {
            this.readPort = readPort;
            this.writePort = writePort;
        }

        /// <summary>Reads an external I/O port. An unconnected input returns FFh.</summary>
        public byte ReadPort(byte port) => readPort?.Invoke(port) ?? 0xff;

        public void WritePort(byte port, byte value) => writePort?.Invoke(port, value);

        public void Interrupt(bool value)
        {
            this.InterruptEnabled = value;
            InterruptChanged?.Invoke(value);
        }

        public delegate void InterruptChangedHandler(bool value);
        public event InterruptChangedHandler? InterruptChanged;

        public bool InterruptEnabled { get; private set; }
    }
}