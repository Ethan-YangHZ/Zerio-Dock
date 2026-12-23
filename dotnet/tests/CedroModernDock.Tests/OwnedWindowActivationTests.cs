using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class OwnedWindowActivationTests
{
 [Fact]public void DisabledTaskbarOwnerActivatesItsEnabledModalEvenWhenLastActiveReturnsOwner(){var root=(IntPtr)10;Assert.Equal((IntPtr)20,OwnedWindowActivationPolicy.Select(root,false,root,new[]{new OwnedActivationWindow((IntPtr)20,root,true,true)}));}
 [Fact]public void NestedModalUsesRootOwnerRelationship(){Assert.Equal((IntPtr)30,OwnedWindowActivationPolicy.Select((IntPtr)10,false,(IntPtr)20,new[]{new OwnedActivationWindow((IntPtr)20,(IntPtr)10,true,false),new OwnedActivationWindow((IntPtr)30,(IntPtr)10,true,true)}));}
 [Fact]public void HiddenAndUnrelatedDialogsAreNeverActivated(){Assert.Equal((IntPtr)10,OwnedWindowActivationPolicy.Select((IntPtr)10,false,(IntPtr)20,new[]{new OwnedActivationWindow((IntPtr)20,(IntPtr)10,false,true),new OwnedActivationWindow((IntPtr)30,(IntPtr)99,true,true)}));}
 [Fact]public void EnabledTaskbarWindowRetainsNormalActivation(){Assert.Equal((IntPtr)10,OwnedWindowActivationPolicy.Select((IntPtr)10,true,(IntPtr)20,new[]{new OwnedActivationWindow((IntPtr)20,(IntPtr)10,true,true)}));}
 [Fact]public void VerifiedLastActiveDialogWinsOverOtherOwnedWindows(){Assert.Equal((IntPtr)30,OwnedWindowActivationPolicy.Select((IntPtr)10,false,(IntPtr)30,new[]{new OwnedActivationWindow((IntPtr)20,(IntPtr)10,true,true),new OwnedActivationWindow((IntPtr)30,(IntPtr)10,true,true)}));}
 [Theory][InlineData(false,false,false)][InlineData(false,true,true)][InlineData(true,false,false)][InlineData(true,true,false)]
 public void PermissionBoundaryIsOnlyRaisedForHigherPrivilegeTargets(bool caller,bool target,bool expected)
 {Assert.Equal(expected,WindowActivationPermission.RequiresElevation(caller,target));}}
