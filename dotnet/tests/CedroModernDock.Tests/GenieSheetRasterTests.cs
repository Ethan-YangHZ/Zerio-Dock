using CedroModernDock.Core.Application;

namespace CedroModernDock.Tests;

public class GenieSheetRasterTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextureFeatureFollowsTheContinuousSheetAcrossUnevenStrips(bool horizontal)
    {
        const int length=120,textureLength=64;
        const uint black=0xff000000,white=0xffffffff;
        var source=new uint[textureLength*textureLength];
        Array.Fill(source,black);
        for(int axis=0;axis<textureLength;axis++)
            for(int cross=29;cross<35;cross++)
                source[horizontal?axis*textureLength+cross:cross*textureLength+axis]=white;
        var mesh=new WindowGenieGeometry.Mesh(new[]
        {
            new WindowGenieGeometry.Row(0,0,112,0),
            new WindowGenieGeometry.Row(64,64,116,.64),
            new WindowGenieGeometry.Row(100,100,120,1)
        },horizontal,0);
        var frame=new uint[length*length];

        WindowGenieRasterizer.Draw(mesh,new(0,0,length,length),source,textureLength,textureLength,frame);

        for(int axis=0;axis<100;axis++)
        {
            // The centre of the source texture must stay at the centre of
            // every scanline, including either side of a mesh boundary.
            var cross=(int)Math.Floor((axis+.5+112+(axis+.5)*.08)/2);
            Assert.Equal(white,frame[horizontal?axis*length+cross:cross*length+axis]);
        }
    }

    [Fact]
    public void SteepEdgeUsesSubpixelCoverageWithoutTransparentSeams()
    {
        var mesh=new WindowGenieGeometry.Mesh(new[]
        {
            new WindowGenieGeometry.Row(.25,4,20,0),
            new WindowGenieGeometry.Row(1.5,14,25,.625),
            new WindowGenieGeometry.Row(2.25,20,28,1)
        },true,0);
        var source=Enumerable.Repeat(0xffffffffu,64).ToArray();
        var frame=Enumerable.Repeat(0xffffffffu,32*4).ToArray();

        WindowGenieRasterizer.Draw(mesh,new(0,0,32,4),source,8,8,frame);

        Assert.Equal(0u,frame[3]);
        Assert.InRange(frame[5]>>24,20u,62u);
        Assert.InRange(frame[8]>>24,130u,159u);
        Assert.Equal(0xffffffffu,frame[32+19]);
        Assert.Equal(0u,frame[3*32+24]);
        Assert.All(frame,pixel=>Assert.Equal(pixel>>24,(pixel>>16)&255));
    }
}
