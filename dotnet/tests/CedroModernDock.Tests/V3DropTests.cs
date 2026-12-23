using System.Reflection;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class V3DropTests {
 [Fact]public void DropPreservesShortcutAndInsertsBetweenExistingPinsWithoutDuplicates(){
  var repository=new Memory(new(){Items=new(){new DockProgramItemModel("A",@"D:\A.exe"),new DockProgramItemModel("B",@"D:\B.exe")}});
  var service=new DockService(repository);var pin=new DockPinningService(service);
  var method=typeof(DockPinningService).GetMethod("PinApplication");Assert.NotNull(method);
  Assert.True((bool)method.Invoke(pin,new object[]{@"D:\Desktop\App.lnk",@"D:\App.exe","App",1})!);
  var item=Assert.IsType<DockFolderItemModel>(service.GetItems()[1]);Assert.Equal(@"D:\Desktop\App.lnk",item.Path);Assert.Equal(@"D:\App.exe",item.ApplicationPath);
  Assert.False(pin.PinProgram(@"D:\App.exe","App"));Assert.Equal(3,service.GetItems().Count);
 }
 [Fact]public void FailedDropSaveRestoresExistingOrder(){
  var repository=new Memory(new(){Items=new(){new DockProgramItemModel("A",@"D:\A.exe")}}){Fail=true};
  var service=new DockService(repository);var method=typeof(DockPinningService).GetMethod("PinApplication");Assert.NotNull(method);
  Assert.Throws<TargetInvocationException>(()=>method.Invoke(new DockPinningService(service),new object[]{@"D:\App.lnk",@"D:\App.exe","App",0}));
  Assert.Equal("A",Assert.Single(service.GetItems()).Label);
 }
 [Fact]public void LaunchpadDropDeduplicatesAlreadySyncedExecutable(){
  var existing=new DockFolderItemModel("Synced",@"D:\Desktop\App.lnk"){ApplicationPath=@"D:\App.exe",DesktopSourcePath=@"D:\Desktop\App.lnk"};
  var repository=new Memory(new(){Launchpad=new(){Migrated=true,Entries=new(){existing}}});
  Assert.False(new LaunchpadService(new(repository)).Add("Other source",@"D:\Other\App.lnk",@"D:\App.exe"));
  Assert.Same(existing,Assert.Single(repository.Model.Launchpad!.Entries));
 }
 class Memory(DockModel model):IDockRepository{public DockModel Model=>model;public bool Fail;public DockModel Load()=>model;public void Save(DockModel d){if(Fail)throw new IOException("Private test failure");}}
}