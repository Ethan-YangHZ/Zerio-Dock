using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class WindowsNewMenuTests
{
    [Fact]
    public void ReadsActualWindowsNewTypesWithoutCreatingFilesAndReleasesSession()
    {
        Exception? failure=null;
        var worker=new Thread(()=>
        {
            try
            {
                var session=WindowsNewMenu.Open(IntPtr.Zero,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                using(session)
                {
                    Assert.Contains(session.Entries,e=>!e.Separator&&e.Enabled&&!string.IsNullOrWhiteSpace(e.Label));
                    Assert.Throws<ArgumentOutOfRangeException>(()=>session.Execute(0));
                }
                session.Dispose();Assert.Throws<ObjectDisposedException>(()=>session.Execute(1));
            }
            catch(Exception e){failure=e;}
        });
        worker.SetApartmentState(ApartmentState.STA);worker.IsBackground=true;worker.Start();
        Assert.True(worker.Join(TimeSpan.FromSeconds(20)),"Windows New handler timed out");Assert.Null(failure);
    }
}
