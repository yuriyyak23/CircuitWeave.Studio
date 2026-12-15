#!/usr/bin/env bash
set -euo pipefail

physical="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
samples="$(cd -- "$physical/../../.." && pwd)"
hybrid="$samples/HybridCPU"
asic="$hybrid/physical-experiment/asic"
yosys="${CW_YOSYS_RUNTIME:-$hybrid/yosys-wsl-runtime}"
openroad="${CW_OPENROAD_RUNTIME:-$asic/openroad-wsl-runtime}"
lock="${CW_OPENROAD_LOCK:-$asic/openroad-wsl-runtime.lock.json}"
sdc="${CW_SDC_PATH:-$physical/sample-virtual-clock.sdc}"
result="${CW_RESULT_DIR:-$physical/results-$(date -u +%Y%m%dT%H%M%SZ)}"

case "${1:---all}" in
  --verify-inputs) exec python3 "$physical/verify-alu-sky130hd-inputs.py" verify "$physical" "$sdc" '' '' '' '' ;;
  --yosys-only) mode=yosys ;;
  --all) mode=all ;;
  *) printf 'Usage: %s [--verify-inputs|--yosys-only|--all]\n' "$0" >&2; exit 2 ;;
esac
test "$#" -le 1
if [[ "$mode" == all ]]; then
  test "$( . /etc/os-release && printf '%s' "$VERSION_ID" )" = 24.04
fi
if [[ -e "$result" || -L "$result" ]]; then
  printf 'Result path already exists: %s\n' "$result" >&2
  exit 1
fi

stage="$(mktemp -d /tmp/cw-alu-openroad.XXXXXX)"
cleanup() {
  chmod -R u+w "$stage" 2>/dev/null || true
  rm -rf -- "$stage"
}
trap cleanup EXIT
python3 "$physical/verify-alu-sky130hd-inputs.py" "$mode" "$physical" "$sdc" "$stage" "$yosys" "$openroad" "$lock"
chmod -R a-w "$stage/input" "$stage/runtime"
mkdir -m 0777 "$stage/output"
mkdir -- "$result"

root="$stage/runtime"
hostlibs="$root/yosys/usr/lib/x86_64-linux-gnu"
loader="$hostlibs/ld-linux-x86-64.so.2"
bwrap="$root/yosys/usr/bin/bwrap"
yosys_libs=/runtime/yosys/usr/lib/x86_64-linux-gnu
yosys_guest_loader="$yosys_libs/ld-linux-x86-64.so.2"
openroad_libs=/runtime/openroad/opt/or-tools/lib:/runtime/openroad/usr/lib/x86_64-linux-gnu:/runtime/openroad/lib/x86_64-linux-gnu
sandbox=(
  --unshare-all --as-pid-1 --die-with-parent --cap-drop ALL --clearenv
  --proc /proc --dev /dev --tmpfs /tmp --dir /work
  --ro-bind "$root" /runtime --ro-bind "$stage/input" /input --bind "$stage/output" /output
  --dir /lib64 --ro-bind "$loader" /lib64/ld-linux-x86-64.so.2
  --ro-bind "$root/yosys/usr/bin/yosys-abc" /lib64/yosys-abc
  --dir /bin --ro-bind "$root/yosys/usr/bin/dash" /bin/sh
  --dir /usr --dir /usr/share --dir /usr/lib
  --ro-bind "$root/yosys/usr/share/yosys" /usr/share/yosys
  --setenv HOME /tmp --setenv TMPDIR /tmp --setenv LC_ALL C
  --chdir /work --uid 65534 --gid 65534
)
run_sandbox() {
  timeout --signal=INT --kill-after=5s 180s "$loader" --library-path "$hostlibs"     "$root/yosys/usr/bin/prlimit" --cpu=180 --as=4294967296 --fsize=104857600 --nproc=32 --     "$loader" --library-path "$hostlibs" "$bwrap" "${sandbox[@]}" "$@"
}
run_yosys() {
  run_sandbox --setenv LD_LIBRARY_PATH "$yosys_libs"     "$yosys_guest_loader" --library-path "$yosys_libs" /runtime/yosys/usr/bin/yosys "$@"
}

run_yosys -V | tee "$result/yosys-version.log"
yosys_script='read_verilog -sv /input/candidate.sv; hierarchy -check -top synthetic_selected_carry_alu; synth -top synthetic_selected_carry_alu -noabc; check -assert; dfflibmap -liberty /input/sky130_fd_sc_hd__tt_025C_1v80.lib; abc -liberty /input/sky130_fd_sc_hd__tt_025C_1v80.lib; clean; tee -q -o /output/yosys-stat.json stat -top synthetic_selected_carry_alu -liberty /input/sky130_fd_sc_hd__tt_025C_1v80.lib -json; write_verilog -noattr -noexpr /output/alu_mapped.v; write_json /output/alu_mapped.json'
run_yosys -Q -p "$yosys_script" >"$result/yosys.log" 2>&1
cp -- "$stage/output/alu_mapped.v" "$stage/output/alu_mapped.json" "$stage/output/yosys-stat.json" "$result/"

if [[ "$mode" == all ]]; then
  cp -- "$physical/alu-sky130hd-place-probe.tcl" "$stage/place.tcl"
  chmod a-w "$stage/place.tcl"
  sandbox+=(
    --ro-bind "$stage/place.tcl" /place.tcl
    --ro-bind "$root/openroad/usr/lib/tcltk" /usr/lib/tcltk
    --ro-bind "$root/openroad/usr/share/tcltk" /usr/share/tcltk
    --setenv TCL_LIBRARY /usr/share/tcltk/tcl8.6
    --setenv TCLLIBPATH /usr/lib/tcltk/x86_64-linux-gnu/tclreadline2.3.8
    --setenv LD_LIBRARY_PATH "$openroad_libs"
  )
  run_openroad() {
    run_sandbox /runtime/openroad/lib64/ld-linux-x86-64.so.2 --library-path "$openroad_libs"       /runtime/openroad/usr/bin/openroad "$@"
  }
  run_openroad -version | tee "$result/openroad-version.log"
  run_openroad -no_init -no_splash -exit -threads 1     -metrics /output/openroad-metrics.json /place.tcl >"$result/openroad-place.log" 2>&1
  cp -- "$stage/output/openroad-metrics.json" "$stage/output/alu_placed.def" "$stage/output/alu_placed.odb" "$result/"
fi

(cd -- "$result"; sha256sum -- *) >"$stage/sha256sums.txt"
cp -- "$stage/sha256sums.txt" "$result/"
