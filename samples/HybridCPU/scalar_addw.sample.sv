// Handwritten Studio sample. No synthesis or equivalence check was run.
module scalar_addw_preview(
    input logic [31:0] a, b,
    output logic [63:0] result
);
    logic [31:0] sum;
    assign sum = a + b;
    assign result = {{32{sum[31]}}, sum};
endmodule
