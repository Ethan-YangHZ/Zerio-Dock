using CedroModernDock.Core.Application;
using CedroModernDock.Infrastructure.Windows.Native;
using Control=CedroModernDock.Infrastructure.Windows.Native.WindowCaptionTargets.Control;

namespace CedroModernDock.Tests;

public class WindowCaptionTargetTests
{
    [Fact]
    public void CustomQtMinimizeControlUsesItsActualAccessibleRectangle()
    {
        var frame=new WindowZoomRect(511,277,1380,1020);
        var min=new WindowZoomRect(1747,277,72,72);
        var nodes=new[]{new Control("","HomePageMainWindow.HomePageTitleClass.minBtn","UiKit::SvgPushButton",min,-1,true),
            new Control("","HomePageMainWindow.HomePageTitleClass.closeBtn","UiKit::SvgPushButton",new(1819,277,72,72),-1,true)};
        Assert.Equal(min,Assert.Single(WindowCaptionTargets.FindMinimizeTargets(nodes,frame,true,false)));
    }
    [Theory]
    [InlineData(1)] [InlineData(1.5)] [InlineData(2)]
    public void UnnamedWebCaptionUsesSemanticControlGroupAndCloseSibling(double dpi)
    {
        var (nodes,frame)=WebCaption(dpi);
        Assert.Equal(nodes[1].Bounds,Assert.Single(WindowCaptionTargets.FindMinimizeTargets(nodes,frame,true,true)));
    }
    [Fact]
    public void ThreeOrdinaryToolbarActionsAreNeverAssumedToBeWindowControls()
    {
        var (nodes,frame)=WebCaption(1);
        nodes[0]=nodes[0] with{Class="document_toolbar"};
        Assert.Empty(WindowCaptionTargets.FindMinimizeTargets(nodes,frame,true,true));
    }
    [Fact]
    public void UnnamedGroupRequiresARecognizedCloseControlAndAdjacentGeometry()
    {
        var (nodes,frame)=WebCaption(1);
        nodes[3]=nodes[3] with{Class=""};
        Assert.Empty(WindowCaptionTargets.FindMinimizeTargets(nodes,frame,true,true));
        (nodes,frame)=WebCaption(1);
        nodes[2]=nodes[2] with{Bounds=nodes[2].Bounds with{Y=50}};
        Assert.Empty(WindowCaptionTargets.FindMinimizeTargets(nodes,frame,true,true));
    }
    [Fact]
    public void DisabledMinimizationAndContentButtonsDoNotGetIntercepted()
    {
        var (nodes,frame)=WebCaption(1);
        Assert.Empty(WindowCaptionTargets.FindMinimizeTargets(nodes,frame,false,true));
        Assert.Empty(WindowCaptionTargets.FindMinimizeTargets(nodes,frame,true,false));
        nodes=new[]{new Control("Minimize","","",new(100,400,40,30),-1,true)};
        Assert.Empty(WindowCaptionTargets.FindMinimizeTargets(nodes,frame,true,true));
    }
    [Theory]
    [InlineData("Minimum order")] [InlineData("Administrator")] [InlineData("Minimized apps")]
    public void SimilarWordsDoNotMatchTheMinimizeAction(string name)
    {
        Assert.Empty(WindowCaptionTargets.FindMinimizeTargets(new[]{new Control(name,"","",new(100,0,40,30),-1,true)},new(0,0,500,500),true,true));
    }
    private static (Control[],WindowZoomRect) WebCaption(double scale)
    {
        WindowZoomRect R(int x,int y,int w,int h)=>new((int)(x*scale),(int)(y*scale),(int)(w*scale),(int)(h*scale));
        return (new[]{new Control("","","window_controls",R(300,0,150,44),-1,false),
            new Control("","","windows_icon_bg",R(300,0,50,44),0,true),
            new Control("","","windows_icon_bg windows_icon_bg_hover",R(350,0,50,44),0,true),
            new Control("","","windows_icon_bg close_icon",R(400,0,50,44),0,true)},R(0,0,450,700));
    }

    [Theory]
    [InlineData(8, true)]
    [InlineData(9, false)]
    [InlineData(20, false)]
    [InlineData(15, false)]
    [InlineData(1, null)]
    [InlineData(2, null)]
    public void ExplicitNativeButtonsCannotFallThroughToCustomGeometry(int hit, bool? expected)
        => Assert.Equal(expected, WindowMinimizeInterceptor.NativeMinimizeHit(hit));

    [Theory]
    [InlineData("还原")]
    [InlineData("最大化")]
    [InlineData("Maximize")]
    [InlineData("Restore")]
    public void MaximizeOrRestoreOverridesMisleadingIdsAndGuessedOrder(string name)
    {
        var (nodes,frame)=WebCaption(1);
        nodes[1]=nodes[1] with { Name=name, Id="minBtn" };
        Assert.Empty(WindowCaptionTargets.FindMinimizeTargets(nodes,frame,true,true));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void CustomStripRequiresMinusBoxAndCloseAtMatchingPitch(double scale)
    {
        int width=(int)(220*scale),height=(int)(60*scale), y=(int)(16*scale);
        int pitch=(int)(44*scale), x=width-pitch*5/2, radius=(int)(5*scale);
        var pixels=new uint[width*height];
        void Dot(int a,int b) => pixels[(y+b)*width+x+a]=0xffffffff;
        for(int d=-radius;d<=radius;d++)
        {
            Dot(d,0);
            Dot(pitch+d,-radius); Dot(pitch+d,radius);
            Dot(pitch-radius,d); Dot(pitch+radius,d);
        }
        Assert.Null(CaptionGlyphs.Find(pixels,width,scale));
        for(int d=-radius;d<=radius;d++)
        {
            Dot(pitch*2+d,d); Dot(pitch*2+d,-d);
        }
        var rect=CaptionGlyphs.Find(pixels,width,scale);
        Assert.True(rect.HasValue);
        Assert.InRange(x,rect.Value.X,rect.Value.X+rect.Value.Width-1);
        Assert.True(rect.Value.X+rect.Value.Width < x+pitch/2);
        Assert.InRange(y,rect.Value.Y,rect.Value.Y+rect.Value.Height-1);
    }

    [Theory]
    [InlineData(426,86,1670,1258)]
    [InlineData(0,0,2560,1600)]
    [InlineData(-1920,120,1400,850)]
    public void CaptionTracksRightEdgeAcrossMaximizeAndRestore(int left,int top,int width,int height)
    {
        var measured = new WindowZoomRect(1468,3,62,48);
        var current = new WindowZoomRect(left,top,width,height);
        bool Hit(int fromRight,int y) => WindowCaptionTargets.ContainsCaptionPoint(measured,1670,current,
            new POINT { X=left+width-fromRight,Y=top+y });
        Assert.True(Hit(170,26));
        Assert.True(Hit(155,43));
        Assert.False(Hit(103,26)); // Maximize / restore
        Assert.False(Hit(34,26));  // Close
        Assert.False(Hit(170,52));
        if(width!=1670) Assert.False(Hit(width-1499,26));
    }
}
