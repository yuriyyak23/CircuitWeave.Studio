// CircuitWeave Prototype candidate MLIR; not strict admission or accepted RTL.
// prototype-candidate-design-sha256: 2584efebd7b1bc5143b2bfdbbde2904b24bb78a65a79f0189e0c3349148391a4
module {
  hw.module @get_low_u16(in %value : i16, out result : i8) {
    %n0002 = hw.constant 255 : i32
    %n0000_zeros = hw.constant 0 : i16
    %n0000 = comb.concat %n0000_zeros, %value : i16, i16
    %n0003 = comb.and bin %n0000, %n0002 : i32
    %n0004 = comb.extract %n0003 from 0 : (i32) -> i8
    hw.output %n0004 : i8
  }
}
