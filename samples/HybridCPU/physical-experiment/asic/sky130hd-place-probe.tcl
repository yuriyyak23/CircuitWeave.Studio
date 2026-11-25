set design_dir [file dirname [file normalize [info script]]]
if {[info exists ::env(CW_RESULT_DIR)]} {
  set result_dir [file normalize $::env(CW_RESULT_DIR)]
} else {
  set result_dir [file join $design_dir results]
}
set stage_dir [file normalize $::env(CW_STAGE_DIR)]

read_lef [file join $stage_dir input sky130_fd_sc_hd.tlef]
read_lef [file join $stage_dir input sky130_fd_sc_hd_merged.lef]
read_liberty [file join $stage_dir input sky130_fd_sc_hd__tt_025C_1v80.lib]
read_verilog [file join $result_dir scalar_addw_mapped.v]
link_design scalar_addw_preview

# Experimental geometry only: the synthetic RTL has no sourced board/core
# dimensions, SDC, pin assignment, power grid or package model.
initialize_floorplan -die_area {0 0 100 100} -core_area {5 5 95 95} -site unithd
make_tracks met2
make_tracks met3
place_pins -hor_layers met3 -ver_layers met2
global_placement -density 0.25
detailed_placement
report_design_area
write_def [file join $result_dir scalar_addw_placed.def]
write_db [file join $result_dir scalar_addw_placed.odb]
