// CircuitWeave Prototype candidate MLIR; not strict admission or accepted RTL.
// prototype-candidate-design-sha256: f38efa206842dbb5f075ad5faeae7077e761c3eaf3d738ecbc047da27c2fe695
module {
  hw.module @get_high_u16(in %value : i16, out result : i8) {
    %n0003 = hw.constant 8 : i32
    %n0007 = hw.constant 255 : i32
    %n0000_zeros = hw.constant 0 : i16
    %n0000 = comb.concat %n0000_zeros, %value : i16, i16
    %n0005_amount_low = comb.extract %n0003 from 0 : (i32) -> i5
    %n0005_amount_zero = hw.constant 0 : i27
    %n0005_amount = comb.concat %n0005_amount_zero, %n0005_amount_low : i27, i5
    %n0005 = comb.shrs bin %n0000, %n0005_amount : i32
    %n0008 = comb.and bin %n0005, %n0007 : i32
    %n0009 = comb.extract %n0008 from 0 : (i32) -> i8
    hw.output %n0009 : i8
  }
}
