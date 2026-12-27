"""Exercise the producer's Tcl binary encoder and the guest frame payload."""
import base64
import pathlib
import re
import tempfile
import tkinter
import subprocess

root = pathlib.Path(__file__).resolve().parents[2]
source = (root / 'src/CircuitWeave.Studio.ToolProviders/External/OpenRoadWslPhysicalRun.cs').read_text(encoding='utf-8-sig')
encoder = re.search(r'chan puts \$file \[binary encode base64 -maxlen 0 \$bytes\]', source).group()
tcl = tkinter.Tcl()
with tempfile.TemporaryDirectory() as directory:
    output = pathlib.Path(directory) / 'frame.b64'
    for size in (1, 3, 76, 65537, 524288):
        raw = bytes((i * 73 + 19) % 256 for i in range(size))
        tcl.call('set', 'bytes', raw)
        tcl.call('set', 'path', str(output))
        tcl.eval('set file [open $path wb]; ' + encoder + '; close $file')
        encoded = output.read_bytes()
        assert encoded == base64.b64encode(raw) + b'\n', size
        shell = 'IFS= read -r payload || exit 1; frame=CW_OPENROAD_ROUTED_DEF_BASE64; printf \'\\n%s_BEGIN\\n%s\\n%s_END\\n\' "$frame" "$payload" "$frame"\n'
        # Feed the encoded line to the same read operation through a heredoc.
        script = shell.replace('IFS= read -r payload || exit 1; ',
            "IFS= read -r payload <<'CW_PAYLOAD'\n" + encoded.decode('ascii') + 'CW_PAYLOAD\n').encode('ascii')
        frame = subprocess.run(['bash'], input=script, capture_output=True, check=True).stdout
        assert frame == b'\nCW_OPENROAD_ROUTED_DEF_BASE64_BEGIN\n' + encoded.rstrip(b'\n') + b'\nCW_OPENROAD_ROUTED_DEF_BASE64_END\n', (size, frame[:100], encoded[:100])
        payload = frame.split(b'\n')[2]
        assert base64.b64decode(payload, validate=True) == raw, size
print('F18 Tcl encoder and synthetic frame byte checks PASS (1, 3, 76, 65537, 524288)')
