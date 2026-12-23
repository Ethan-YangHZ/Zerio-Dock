using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class V3EdgePositionTests{
 [Theory][InlineData(1)][InlineData(1.25)][InlineData(1.5)][InlineData(2)]
 public void FlushBottomUsesPhysicalScreenAndMeasuredDipSize(double scale){
  var model=new DockModel{PositioningMode=DockPositioningMode.STATIC};
  var property=typeof(DockModel).GetProperty("BottomFlush");Assert.NotNull(property);property.SetValue(model,true);
  var service=new DockPositioningService(new DockService(new Memory(model)));
  var bounds=new ScreenBounds(-2560,-200,2560,1440);var result=service.ResolvePosition(500,80,bounds,scale);
  Assert.Equal(DockPositioningService.SnapToPixel(-2560+(2560-500*scale)/2),result.X);
  Assert.Equal(DockPositioningService.SnapToPixel(1240-80*scale),result.Y);
 }
 [Theory][InlineData(DockEdge.Top)][InlineData(DockEdge.Bottom)]
 public void HorizontalEdgeKeepsInsertionX(DockEdge edge){
  var point=DockAutoHideGeometry.ProjectDrop(87,900,10,20,300,60,edge,false);
  Assert.Equal(87,point.X);Assert.Equal(50,point.Y);
 }
 [Theory][InlineData(DockEdge.Left)][InlineData(DockEdge.Right)]
 public void VerticalEdgeKeepsInsertionY(DockEdge edge){
  var point=DockAutoHideGeometry.ProjectDrop(900,87,10,20,60,300,edge,true);
  Assert.Equal(40,point.X);Assert.Equal(87,point.Y);
 }
 [Fact]public void FlushBottomVerticalDropInsertsAtEnd(){
  var point=DockAutoHideGeometry.ProjectDrop(87,900,10,20,60,300,DockEdge.Bottom,true);
  Assert.Equal(40,point.X);Assert.Equal(319,point.Y);
 }
 class Memory(DockModel model):IDockRepository{public DockModel Load()=>model;public void Save(DockModel d){}}
}
