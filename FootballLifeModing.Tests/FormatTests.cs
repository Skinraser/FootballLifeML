using FootballLifeModing.Core.Pes;

namespace FootballLifeModing.Tests;

public class FormatTests
{
    [Fact]
    public void Wesys_round_trip_keeps_flags_and_sizes()
    {
        var plain = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray();
        var packed = Wesys.Pack(plain, [0x00, 0x02, 0x01]);

        Assert.Equal("WESYS", System.Text.Encoding.ASCII.GetString(packed, 3, 5));
        Assert.Equal((uint)plain.Length, Bin.U32(packed, 12));
        Assert.Equal((uint)(packed.Length - Wesys.HeaderSize), Bin.U32(packed, 8));
        Assert.Equal([0x00, 0x02, 0x01], Wesys.Flags(packed));
        Assert.Equal(plain, Wesys.Unpack(packed));
    }

    [Theory]
    [InlineData(2, 16)]    // England
    [InlineData(24, 192)]  // Japan
    [InlineData(29, 232)]  // first new-country region
    [InlineData(33, 9)]    // above 31: the sixth bit in bit 0 (fl26reg64)
    public void Region_byte_encoding(int region, int stored)
    {
        Assert.Equal(stored, Regions.Encode(region));
        Assert.Equal(region, Regions.Decode((byte)stored));
    }

    [Fact]
    public void Regulation_names_are_two_runs_of_ten()
    {
        var g = new byte[RegulationRec.Size];
        Competitions.PutNames(g, "Prva Liga");

        Assert.Equal(0x14, RegulationRec.NameAt(0));
        Assert.Equal(0x14 + 9 * 0x73, RegulationRec.NameAt(9));
        Assert.Equal(0x4b2, RegulationRec.NameAt(10));
        for (var k = 0; k < 20; k++)
            Assert.Equal("Prva Liga", Bin.CStr(g.AsSpan(RegulationRec.NameAt(k), RegulationRec.NameSlot)));
        // the 32 bytes between the runs stay untouched
        Assert.All(g[(0x14 + 10 * 0x73)..0x4b2], b => Assert.Equal(0, b));
    }

    [Fact]
    public void Tier_and_legs_share_the_rules_dword()
    {
        var g = new byte[RegulationRec.Size];
        Bin.PutU32(g, RegulationRec.Rules, 0xffffffff);
        Competitions.SetTier(g, 2);
        Competitions.SetLegs(g, 3);

        Assert.Equal(2, Competitions.GetTier(g));
        Assert.Equal(3, Competitions.GetLegs(g));
        Assert.Equal(0xfffd3fffu, Bin.U32(g, RegulationRec.Rules)); // only bits 12-17 changed
    }

    [Theory]
    [InlineData("Dinamo Zagreb", 69, "Dinamo Zagreb")]
    [InlineData("ABCDE", 3, "ABC")]
    [InlineData("Žžž", 3, "Ž")]      // Ž is 2 bytes: a third byte would cut the second letter
    public void Text_fields_never_cut_a_letter(string text, int max, string expected)
    {
        Assert.Equal(expected, System.Text.Encoding.UTF8.GetString(Bin.Utf8Prefix(text, max)));
    }
}
