// Handwritten Studio sample. No optimization pass was run.
module {
  hw.module @scalar_addw_preview(in %a : i32, in %b : i32, out result : i64) {
    %sum = comb.add %a, %b : i32
    %sign = comb.extract %sum from 31 : (i32) -> i1
    %upper = comb.replicate %sign : (i1) -> i32
    %result = comb.concat %upper, %sum : i32, i32
    hw.output %result : i64
  }
}
