#!/usr/bin/env bash
set -euo pipefail

script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
sample_dir="$(cd -- "$script_dir/../.." && pwd)"
runtime="$sample_dir/yosys-wsl-runtime"
runtime_lock="$sample_dir/yosys-wsl-runtime.lock.json"
openroad_runtime="$script_dir/openroad-wsl-runtime"
openroad_lock="$script_dir/openroad-wsl-runtime.lock.json"
result_dir="${CW_RESULT_DIR:-$script_dir/results}"
rtl="$sample_dir/scalar_addw.sample.sv"
liberty="$runtime/usr/share/yosys/sky130_fd_sc_hd__tt_025C_1v80.lib"
tech_lef="$script_dir/sky130hd/lef/sky130_fd_sc_hd.tlef"
cell_lef="$script_dir/sky130hd/lef/sky130_fd_sc_hd_merged.lef"
expected_openroad="26Q2-1164-g08f67ee5ec"
openroad_bin="/usr/bin/openroad"
package_manifest="$script_dir/openroad-ubuntu-24.04-packages.json"

sha256() { sha256sum "$1" | cut -d' ' -f1 | tr '[:lower:]' '[:upper:]'; }
test "$(. /etc/os-release && printf '%s' "$VERSION_ID")" = 24.04
test "$(sha256 "$runtime_lock")" = C635A2EAE2486E19DDAE359064A45D7A53FFD028C14C11060AFF585D120CC6E2
test "$(sha256 "$package_manifest")" = 2C302B879968FE4114583C0E6ECB15DDE259705CDF5741BA9696C5C48C58B844
test "$(sha256 "$rtl")" = DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4
test "$(sha256 "$runtime/usr/bin/yosys")" = 30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F
test "$(sha256 "$liberty")" = EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9
test "$(sha256 "$tech_lef")" = 8E99B4E8B016DB0713029EBCAE6B2CC2AEDD9C2C49682E2F23521DD0B1A2085E
test "$(sha256 "$cell_lef")" = 44180AAA0068B1FCB0789F128B090304C01AD48F511D3F7AFA66C90B3E176EC5
test "$(sha256 "$openroad_lock")" = 7B5E67856FED8B2B92456840A371C13F601AF2A28602D09BAC5E6CE087F50B18
test "$("$openroad_bin" -version | awk '{print $1}')" = "$expected_openroad"
test "$(sha256 "$openroad_bin")" = FCD7DCFC37D329BD43A7EDE75805319A2E70E6879DA11D42B4FD1C2E50E645C3
test "$("$runtime/usr/bin/yosys" -V)" = "Yosys 0.52 (git sha1 fee39a3284c90249e1d9684cf6944ffbbcbb8f90)"

test ! -e "$result_dir"

python3 - "$package_manifest" <<'PY'
import json, subprocess, sys
expected = sorted(tuple(p[k] for k in ('package', 'version', 'architecture'))
                  for p in json.load(open(sys.argv[1]))['packages'])
raw = subprocess.check_output(['dpkg-query', '-W', '-f=${Package}\t${Version}\t${Architecture}\n'], text=True)
actual = sorted(tuple(line.split('\t')) for line in raw.splitlines())
if actual != expected:
    raise SystemExit('Ubuntu installed package set differs from the pinned manifest')
print(f'Verified {len(actual)} Ubuntu package pins')
PY

stage="$(mktemp -d /tmp/cw-openroad-stage.XXXXXX)"
case "$stage" in /tmp/cw-openroad-stage.*) ;; *) exit 1 ;; esac
cleanup_stage() {
  chmod -R u+w "$stage" 2>/dev/null || true
  rm -rf -- "$stage"
}
trap cleanup_stage EXIT
mkdir -p "$stage/runtime/yosys" "$stage/runtime/openroad" "$stage/input" "$stage/work" "$stage/output"
cp -a "$runtime/." "$stage/runtime/yosys/"
cp -a "$openroad_runtime/." "$stage/runtime/openroad/"
python3 - "$runtime_lock" "$stage/runtime/yosys" <<'PY'
import hashlib, json, pathlib, sys
lock = json.loads(pathlib.Path(sys.argv[1]).read_text())
root = pathlib.Path(sys.argv[2])
for item in lock:
    path = root.joinpath(*item['path'].split('/'))
    data = path.read_bytes()
    if len(data) != item['length'] or hashlib.sha256(data).hexdigest().upper() != item['sha256']:
        raise SystemExit(f"runtime pin mismatch: {item['path']}")
print(f"Verified {len(lock)} pinned Yosys runtime files")
PY
python3 - "$openroad_lock" "$stage/runtime/openroad" <<'PY'
import hashlib, json, pathlib, sys
lock = json.loads(pathlib.Path(sys.argv[1]).read_text())
root = pathlib.Path(sys.argv[2])
entries = lock['files']
identity = ''.join(f"{item['path']}\t{item['length']}\t{item['sha256']}\n" for item in entries).encode()
if hashlib.sha256(identity).hexdigest().upper() != lock['identitySha256']:
    raise SystemExit('OpenROAD runtime aggregate identity mismatch')
for item in entries:
    path = root.joinpath(*item['path'].split('/'))
    data = path.read_bytes()
    if len(data) != item['length'] or hashlib.sha256(data).hexdigest().upper() != item['sha256']:
        raise SystemExit(f"OpenROAD runtime pin mismatch: {item['path']}")
print(f"Verified {len(entries)} pinned OpenROAD runtime files")
PY
cp -- "$rtl" "$stage/input/candidate.sv"
cp -- "$liberty" "$stage/input/sky130_fd_sc_hd__tt_025C_1v80.lib"
cp -- "$tech_lef" "$stage/input/sky130_fd_sc_hd.tlef"
cp -- "$cell_lef" "$stage/input/sky130_fd_sc_hd_merged.lef"
cp -- "$script_dir/sky130hd-place-probe.tcl" "$stage/sky130hd-place-probe.tcl"
test "$(sha256 "$stage/input/candidate.sv")" = DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4
test "$(sha256 "$stage/input/sky130_fd_sc_hd__tt_025C_1v80.lib")" = EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9
test "$(sha256 "$stage/input/sky130_fd_sc_hd.tlef")" = 8E99B4E8B016DB0713029EBCAE6B2CC2AEDD9C2C49682E2F23521DD0B1A2085E
test "$(sha256 "$stage/input/sky130_fd_sc_hd_merged.lef")" = 44180AAA0068B1FCB0789F128B090304C01AD48F511D3F7AFA66C90B3E176EC5
chmod -R a-w "$stage/runtime" "$stage/input" "$stage/sky130hd-place-probe.tcl"
chmod 777 "$stage/output"
mkdir -p "$(dirname -- "$result_dir")"
mkdir "$result_dir"

runtime_root="$stage/runtime"
yosys_libs="/runtime/yosys/usr/lib/x86_64-linux-gnu"
openroad_libs="/runtime/openroad/opt/or-tools/lib:/runtime/openroad/usr/lib/x86_64-linux-gnu:/runtime/openroad/lib/x86_64-linux-gnu"
bwrap_bin="$runtime_root/yosys/usr/bin/bwrap"
host_loader="$runtime_root/yosys/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"
host_libs="$runtime_root/yosys/usr/lib/x86_64-linux-gnu"
sandbox=(
  --unshare-all --as-pid-1 --die-with-parent --cap-drop ALL
  --proc /proc --dev /dev --tmpfs /tmp --dir /work
  --ro-bind "$runtime_root" /runtime
  --ro-bind "$stage/input" /input
  --dir /stage --ro-bind "$stage/input" /stage/input
  --ro-bind "$stage/sky130hd-place-probe.tcl" /stage/sky130hd-place-probe.tcl
  --bind "$stage/output" /output
  --dir /lib64
  --ro-bind "$runtime_root/yosys/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2" /lib64/ld-linux-x86-64.so.2
  --ro-bind "$runtime_root/yosys/usr/lib/x86_64-linux-gnu/yosys-abc" /lib64/yosys-abc
  --dir /bin --ro-bind "$runtime_root/yosys/usr/bin/dash" /bin/sh
  --dir /usr --dir /usr/share --dir /usr/lib
  --ro-bind "$runtime_root/yosys/usr/share/yosys" /usr/share/yosys
  --ro-bind "$runtime_root/openroad/usr/lib/tcltk" /usr/lib/tcltk
  --ro-bind "$runtime_root/openroad/usr/share/tcltk" /usr/share/tcltk
  --setenv HOME /tmp
  --setenv TMPDIR /tmp
  --setenv TCL_LIBRARY /usr/share/tcltk/tcl8.6
  --setenv TCLLIBPATH /usr/lib/tcltk/x86_64-linux-gnu/tclreadline2.3.8
  --setenv CW_STAGE_DIR /stage
  --setenv CW_RESULT_DIR /output
  --chdir /work --uid 65534 --gid 65534
)
run_sandbox() {
  local library_path="$1"
  shift
  timeout --signal=INT --kill-after=5s 180s prlimit --cpu=180 --as=4294967296 \
    --fsize=104857600 --nproc=32 -- "$host_loader" --library-path "$host_libs" \
    "$bwrap_bin" "${sandbox[@]}" --setenv LD_LIBRARY_PATH "$library_path" "$@"
}

yosys_script="read_verilog -sv /input/candidate.sv; hierarchy -check -top scalar_addw_preview; synth -top scalar_addw_preview -noabc; dfflibmap -liberty /input/sky130_fd_sc_hd__tt_025C_1v80.lib; abc -liberty /input/sky130_fd_sc_hd__tt_025C_1v80.lib; clean; tee -q -o /output/yosys-stat.json stat -top scalar_addw_preview -liberty /input/sky130_fd_sc_hd__tt_025C_1v80.lib -json; write_verilog -noattr -noexpr /output/scalar_addw_mapped.v"
run_sandbox "$yosys_libs" /runtime/yosys/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2 \
  --library-path "$yosys_libs" /runtime/yosys/usr/bin/yosys -Q -p "$yosys_script" \
  >"$result_dir/yosys.log" 2>&1
run_sandbox "$openroad_libs" /runtime/openroad/lib64/ld-linux-x86-64.so.2 --library-path "$openroad_libs" \
  /runtime/openroad/usr/bin/openroad -no_init -no_splash -exit -threads 1 \
  -metrics /output/openroad-metrics.json /stage/sky130hd-place-probe.tcl \
  >"$result_dir/openroad-place.log" 2>&1

cp -- "$stage/output/yosys-stat.json" "$result_dir/yosys-stat.json"
cp -- "$stage/output/scalar_addw_mapped.v" "$result_dir/scalar_addw_mapped.v"
cp -- "$stage/output/openroad-metrics.json" "$result_dir/openroad-metrics.json"
cp -- "$stage/output/scalar_addw_placed.def" "$result_dir/scalar_addw_placed.def"
cp -- "$stage/output/scalar_addw_placed.odb" "$result_dir/scalar_addw_placed.odb"

sha256sum "$rtl" "$runtime/usr/bin/yosys" "$openroad_runtime/usr/bin/openroad" \
  "$liberty" "$tech_lef" "$cell_lef" \
  "$result_dir/scalar_addw_mapped.v" "$result_dir/yosys-stat.json" \
  "$result_dir/openroad-metrics.json" "$result_dir/scalar_addw_placed.def" \
  "$result_dir/scalar_addw_placed.odb" | tee "$result_dir/sha256sums.txt"
