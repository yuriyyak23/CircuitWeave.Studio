#!/usr/bin/env bash
set -euo pipefail

script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
sample_dir="$(cd -- "$script_dir/../.." && pwd)"
runtime="$sample_dir/yosys-wsl-runtime"
runtime_lock="$sample_dir/yosys-wsl-runtime.lock.json"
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
test "$(sha256 "$package_manifest")" = 3F5B55D77733E60E7166678032CC08E6ECE7FFC3CD70ADE4D93DDCB79803AC17
test "$(sha256 "$rtl")" = DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4
test "$(sha256 "$runtime/usr/bin/yosys")" = 30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F
test "$(sha256 "$liberty")" = EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9
test "$(sha256 "$tech_lef")" = 8E99B4E8B016DB0713029EBCAE6B2CC2AEDD9C2C49682E2F23521DD0B1A2085E
test "$(sha256 "$cell_lef")" = 44180AAA0068B1FCB0789F128B090304C01AD48F511D3F7AFA66C90B3E176EC5
test "$("$openroad_bin" -version | awk '{print $1}')" = "$expected_openroad"
test "$(sha256 "$openroad_bin")" = FCD7DCFC37D329BD43A7EDE75805319A2E70E6879DA11D42B4FD1C2E50E645C3
test "$("$runtime/usr/bin/yosys" -V)" = "Yosys 0.52 (git sha1 fee39a3284c90249e1d9684cf6944ffbbcbb8f90)"

mkdir -p "$(dirname -- "$result_dir")"
mkdir "$result_dir"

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
mkdir -p "$stage/runtime" "$stage/input"
cp -a "$runtime/." "$stage/runtime/"
python3 - "$runtime_lock" "$stage/runtime" <<'PY'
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
cp -- "$rtl" "$stage/input/candidate.sv"
cp -- "$liberty" "$stage/input/sky130_fd_sc_hd__tt_025C_1v80.lib"
cp -- "$tech_lef" "$stage/input/sky130_fd_sc_hd.tlef"
cp -- "$cell_lef" "$stage/input/sky130_fd_sc_hd_merged.lef"
test "$(sha256 "$stage/input/candidate.sv")" = DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4
test "$(sha256 "$stage/input/sky130_fd_sc_hd__tt_025C_1v80.lib")" = EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9
test "$(sha256 "$stage/input/sky130_fd_sc_hd.tlef")" = 8E99B4E8B016DB0713029EBCAE6B2CC2AEDD9C2C49682E2F23521DD0B1A2085E
test "$(sha256 "$stage/input/sky130_fd_sc_hd_merged.lef")" = 44180AAA0068B1FCB0789F128B090304C01AD48F511D3F7AFA66C90B3E176EC5
chmod -R a-w "$stage/runtime" "$stage/input"

yosys_bin="$stage/runtime/usr/bin/yosys"
stage_liberty="$stage/input/sky130_fd_sc_hd__tt_025C_1v80.lib"
yosys_script="read_verilog -sv $stage/input/candidate.sv; hierarchy -check -top scalar_addw_preview; synth -top scalar_addw_preview -noabc; dfflibmap -liberty $stage_liberty; abc -liberty $stage_liberty; clean; tee -q -o $result_dir/yosys-stat.json stat -top scalar_addw_preview -liberty $stage_liberty -json; write_verilog -noattr -noexpr $result_dir/scalar_addw_mapped.v"
timeout --signal=INT --kill-after=5s 180s \
  prlimit --cpu=180 --as=4294967296 --fsize=104857600 --nproc=32 -- \
  "$yosys_bin" -Q -p "$yosys_script" \
  >"$result_dir/yosys.log" 2>&1

openroad_script="$script_dir/sky130hd-place-probe.tcl"
CW_STAGE_DIR="$stage" timeout --signal=INT --kill-after=5s 180s \
  prlimit --cpu=180 --as=4294967296 --fsize=104857600 --nproc=32 -- \
  "$openroad_bin" -no_init -no_splash -exit -threads 1 \
    -metrics "$result_dir/openroad-metrics.json" \
    "$openroad_script" \
  >"$result_dir/openroad-place.log" 2>&1

sha256sum "$rtl" "$runtime/usr/bin/yosys" "$liberty" "$tech_lef" "$cell_lef" \
  "$result_dir/scalar_addw_mapped.v" "$result_dir/yosys-stat.json" \
  "$result_dir/openroad-metrics.json" "$result_dir/scalar_addw_placed.def" \
  "$result_dir/scalar_addw_placed.odb" | tee "$result_dir/sha256sums.txt"
