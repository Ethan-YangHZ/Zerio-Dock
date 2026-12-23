namespace CedroModernDock.Tests;
using CedroModernDock.Infrastructure.Windows.Persistence;
public sealed class PersistentIconStoreTests : IDisposable
{
 readonly string _root=Path.Combine(Path.Combine(Path.GetTempPath(), "ZerioIconTests"),"icons-"+Guid.NewGuid().ToString("N"));
 readonly Guid _id=Guid.NewGuid();
 public PersistentIconStoreTests(){Directory.CreateDirectory(_root);File.WriteAllBytes(Path.Combine(_root,"image.png"),Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jQZkAAAAASUVORK5CYII="));File.WriteAllText(Path.Combine(_root,"app.exe"),"source");}
 [Fact] public void CacheIdentitySurvivesRestartAndIsSeparateFromSourceAndPixels()
 {
  string source=Path.Combine(_root,"app.exe");var store=new PersistentIconStore(Path.Combine(_root,"cache"));
  store.Store(_id,source,256,Path.Combine(_root,"image.png"));string cached=Assert.IsType<string>(store.Find(_id,source));
  Assert.Contains(_id.ToString("N"),Path.GetFileName(cached));Assert.Equal(cached,new PersistentIconStore(Path.Combine(_root,"cache")).Find(_id,source));
  Assert.Null(store.Find(Guid.NewGuid(),source));Assert.Null(store.Find(_id,source,128));
 }
 [Fact] public void MissingSourceKeepsLastImageButChangedSourceAndCorruptionInvalidate()
 {
  string source=Path.Combine(_root,"app.exe");var store=new PersistentIconStore(Path.Combine(_root,"cache"));
  store.Store(_id,source,256,Path.Combine(_root,"image.png"));var cached=Assert.IsType<string>(store.Find(_id,source));
  File.Delete(source);Assert.Equal(cached,store.Find(_id,source));File.WriteAllText(source,"updated-source");Assert.Null(store.Find(_id,source));
  store.Store(_id,source,256,Path.Combine(_root,"image.png"));File.WriteAllText(cached,"damaged");Assert.Null(store.Find(_id,source));
 }
 [Fact] public void UnchangedPixelsDoNotReplaceThePublishedImage()
 {
  string source=Path.Combine(_root,"app.exe");var store=new PersistentIconStore(Path.Combine(_root,"cache"));
  store.Store(_id,source,256,Path.Combine(_root,"image.png"));var cached=Assert.IsType<string>(store.Find(_id,source));
  var stamp=new DateTime(2001,1,1,0,0,0,DateTimeKind.Utc);File.SetLastWriteTimeUtc(cached,stamp);
  store.Store(_id,source,256,Path.Combine(_root,"image.png"));Assert.Equal(stamp,File.GetLastWriteTimeUtc(cached));
 }
 [Fact] public void ExplicitRefreshInvalidatesPixelsWithoutChangingItemIdentity()
 {
  string source=Path.Combine(_root,"app.exe");var store=new PersistentIconStore(Path.Combine(_root,"cache"));
  store.Store(_id,source,256,Path.Combine(_root,"image.png"));Assert.NotNull(store.Find(_id,source));store.Invalidate();Assert.Null(store.Find(_id,source));
  store.Store(_id,source,256,Path.Combine(_root,"image.png"));Assert.Contains(_id.ToString("N"),store.Find(_id,source));
 }
 public void Dispose(){foreach(var file in Directory.EnumerateFiles(_root,"*",SearchOption.AllDirectories))File.Delete(file);foreach(var dir in Directory.EnumerateDirectories(_root))Directory.Delete(dir);Directory.Delete(_root);}
}