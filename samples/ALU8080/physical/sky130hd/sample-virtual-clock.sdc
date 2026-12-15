# Sample-only virtual-clock constraints for combinational synthetic ALU.
# Not a product timing target or signoff constraint.
create_clock -name sample_virtual_clk -period 10.0
set_input_delay 1.0 -clock sample_virtual_clk [get_ports {a* b* choose_carry}]
set_output_delay 1.0 -clock sample_virtual_clk [get_ports {result* cy ac z s p}]
set_input_transition 0.10 [get_ports {a* b* choose_carry}]
set_load 0.005 [get_ports {result* cy ac z s p}]