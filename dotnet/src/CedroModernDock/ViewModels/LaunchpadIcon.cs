using Avalonia;
using Avalonia.Media;
namespace CedroModernDock.ViewModels;
public static class LaunchpadIcon
{
    public static DrawingImage Create()
    {
        var group=new DrawingGroup();
        for(int row=0;row<3;row++)for(int col=0;col<3;col++)
        {
            double x=4+col*32,y=4+row*32;
            var glass=new LinearGradientBrush{StartPoint=new RelativePoint(0,0,RelativeUnit.Relative),EndPoint=new RelativePoint(1,1,RelativeUnit.Relative),GradientStops=new(){new(Color.Parse("#F2FAFF"),0),new(Color.Parse("#9AD0FF"),.55),new(Color.Parse("#5DA5EF"),1)}};
            group.Children.Add(new GeometryDrawing{Brush=new SolidColorBrush(Color.Parse("#506BA7DC")),Geometry=new RectangleGeometry(new Rect(x+1,y+2,28,28),8,8)});
            group.Children.Add(new GeometryDrawing{Brush=glass,Pen=new Pen(new SolidColorBrush(Color.Parse("#E0F2FF")),1),Geometry=new RectangleGeometry(new Rect(x,y,28,28),8,8)});
            group.Children.Add(new GeometryDrawing{Brush=new SolidColorBrush(Color.Parse("#60FFFFFF")),Geometry=new RectangleGeometry(new Rect(x+2,y+2,24,10),6,6)});
        }
        return new DrawingImage{Drawing=group};
    }
}
