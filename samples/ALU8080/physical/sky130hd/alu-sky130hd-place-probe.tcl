read_lef /input/sky130_fd_sc_hd.tlef
read_lef /input/sky130_fd_sc_hd_merged.lef
read_liberty /input/sky130_fd_sc_hd__tt_025C_1v80.lib
read_verilog /output/alu_mapped.v
link_design synthetic_selected_carry_alu
read_sdc /input/sample-virtual-clock.sdc
initialize_floorplan -die_area {0 0 100 100} -core_area {5 5 95 95} -site unithd
make_tracks met2
make_tracks met3
place_pins -hor_layers met3 -ver_layers met2
global_placement -density 0.25
detailed_placement
check_placement -verbose
report_design_area
report_checks -path_delay max
write_def /output/alu_placed.def
write_db /output/alu_placed.odb
