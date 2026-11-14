using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class ConversionTests
{
    [Fact]
    public async Task ImplicitWidening_Runs()
    {
        await AssertRunsAsync("""
            func Main() {
                let i: Int = 10
                let l: Long = i
                let d: Double = i
                Print(i + l)
                Print(i + 2.5)
                Print(d)
            }
            """, "20\n12.5\n10\n");
    }

    [Fact]
    public async Task WideningAppliesToArgumentsAndReturns()
    {
        await AssertRunsAsync("""
            func Twice(x: Long): Long = x * 2
            func AsDouble(i: Int): Double {
                return i
            }
            func Main() {
                let big = 2000000000
                Print(Twice(big))
                Print(AsDouble(3) / 2.0)
            }
            """, "4000000000\n1.5\n");
    }

    [Fact]
    public async Task WideningPreservesBoundaryValues()
    {
        await AssertRunsAsync("""
            func Main() {
                let s: Int8 = -128
                let toLong: Long = s
                Print(toLong)
                let u: UInt32 = 4294967295
                let toDouble: Double = u
                Print(toDouble)
                let b: Byte = 255
                let toULong: UInt64 = b
                Print(toULong)
                let h: Int16 = -32768
                let toFloat: Float = h
                Print(toFloat)
                let w: UInt16 = 65535
                let wide: Double = w
                Print(wide)
                let m = -2147483648
                let ml: Long = m
                Print(ml)
                let c = 'A'
                let code: Int = c
                Print(code)
                let f = 0.1f
                let fd: Double = f
                Print(fd == 0.1)
            }
            """, "-128\n4294967295\n255\n-32768\n65535\n-2147483648\n65\nfalse\n");
    }

    [Fact]
    public async Task MixedOperands_ComputeInTheWiderType()
    {
        await AssertRunsAsync("""
            func Main() {
                let i = 2000000000
                let l = 2000000000L
                Print(i + l)
                let b: Byte = 200
                let u: UInt32 = 4000000000
                Print(b + u)
                let f = 0.5f
                Print(f * 3)
                Print(f + 1.0)
                Print(i < l + 1)
                var d = 1.5
                d += i
                Print(d)
            }
            """, "4000000000\n4000000200\n1.5\n1.5\ntrue\n2000000001.5\n");
    }
}
