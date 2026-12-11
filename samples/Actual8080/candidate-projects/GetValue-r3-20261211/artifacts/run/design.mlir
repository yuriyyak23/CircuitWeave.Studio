// CircuitWeave Prototype candidate MLIR; not strict admission or accepted RTL.
// prototype-candidate-design-sha256: 650e1bbafda1c529ae8547282caffd4dc06383cb5015977f6817442a6e7df9fd
module {
  hw.module @candidate_8080_getvalue(in %hi : i8, in %lo : i8, out result : i16) {
    %n0003 = hw.constant 8 : i32
    %n0000_zeros = hw.constant 0 : i24
    %n0000 = comb.concat %n0000_zeros, %hi : i24, i8
    %n0005_amount_low = comb.extract %n0003 from 0 : (i32) -> i5
    %n0005_amount_zero = hw.constant 0 : i27
    %n0005_amount = comb.concat %n0005_amount_zero, %n0005_amount_low : i27, i5
    %n0005 = comb.shl bin %n0000, %n0005_amount : i32
    %n0007_zeros = hw.constant 0 : i24
    %n0007 = comb.concat %n0007_zeros, %lo : i24, i8
    %n0009 = comb.or bin %n0005, %n0007 : i32
    %n0010 = comb.extract %n0009 from 0 : (i32) -> i16
    hw.output %n0010 : i16
  }
}
