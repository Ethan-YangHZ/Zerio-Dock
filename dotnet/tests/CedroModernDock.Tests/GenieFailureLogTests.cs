using CedroModernDock.Infrastructure.Windows.Diagnostics;

namespace CedroModernDock.Tests;

public class GenieFailureLogTests
{
    [Fact]
    public void FailureEvidenceIsBoundedAndDoesNotNeedAnActiveTraceSession()
    {
        var folder=Path.Combine(Path.GetTempPath(),"zerio-genie-failure-"+Guid.NewGuid().ToString("N"));
        var path=Path.Combine(folder,"failures.jsonl");
        try
        {
            var log=new GenieFailureLog(path,2,1024);
            log.Record((IntPtr)1,true,"capture-unavailable",0);
            log.Record((IntPtr)1,false,"cold-prepare-unavailable",1);
            log.Record((IntPtr)2,false,"ignored-after-limit",1);
            var lines=File.ReadAllLines(path);
            Assert.Equal(2,lines.Length);
            Assert.Contains("capture-unavailable",lines[0]);
            Assert.DoesNotContain("ignored-after-limit",File.ReadAllText(path));
        }
        finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }

    [Fact]
    public void RotationRetainsOnePreviousFileAndAWriteFailureNeverEscapes()
    {
        var folder=Path.Combine(Path.GetTempPath(),"zerio-genie-failure-"+Guid.NewGuid().ToString("N"));
        var path=Path.Combine(folder,"failures.jsonl");
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(path,new string('x',2048));
            var log=new GenieFailureLog(path,4,1024);
            log.Record((IntPtr)1,true,"capture-unavailable",0);
            Assert.True(File.Exists(path+".previous"));
            Assert.Contains("capture-unavailable",File.ReadAllText(path));
            // A directory cannot be used as the log file. Reporting must not
            // change a successful native window operation into an exception.
            var unwritable=new GenieFailureLog(folder,4,1024);
            Assert.Null(Record.Exception(()=>unwritable.Record((IntPtr)1,true,"test",0)));
        }
        finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
}
