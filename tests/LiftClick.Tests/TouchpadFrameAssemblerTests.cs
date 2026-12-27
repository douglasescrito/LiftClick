using LiftClick.Core;
using Xunit;

namespace LiftClick.Tests;

public sealed class TouchpadFrameAssemblerTests
{
    [Fact]
    public void ParallelMode_SinglePacketWithTwoFingers_EmitsCompleteFrame()
    {
        var asm = new TouchpadFrameAssembler();

        Assert.True(asm.BeginPacket(contactCount: 2, physicalButtonInPacket: false));
        asm.AddContact(tip: true, confident: true);
        asm.AddContact(tip: true, confident: true);
        Assert.False(asm.HasPendingContacts);

        Assert.True(asm.TryCompleteFrame(hasConfidenceCap: true, out var frame));
        Assert.Equal(2, frame.ActiveFingers);
        Assert.True(frame.AnyConfident);
        Assert.False(frame.PhysicalButtonDown);
    }

    [Fact]
    public void HybridMode_MultiPacketThreeFingers_WaitsForSecondPacketAndPreservesButton()
    {
        var asm = new TouchpadFrameAssembler();

        // Packet 1 (Synaptics/ELAN hybrid): reports ContactCount = 3, carries first 2 contacts + physical button
        Assert.True(asm.BeginPacket(contactCount: 3, physicalButtonInPacket: true));
        asm.AddContact(tip: true, confident: true);
        asm.AddContact(tip: true, confident: true);

        // Must NOT complete prematurely after Packet 1
        Assert.True(asm.HasPendingContacts);
        Assert.False(asm.TryCompleteFrame(hasConfidenceCap: true, out _));

        // Packet 2: ContactCount = 0 (continuation), carries 3rd contact, button field cleared in continuation
        Assert.True(asm.BeginPacket(contactCount: 0, physicalButtonInPacket: false));
        asm.AddContact(tip: true, confident: false);
        Assert.False(asm.HasPendingContacts);

        Assert.True(asm.TryCompleteFrame(hasConfidenceCap: true, out var frame));
        Assert.Equal(3, frame.ActiveFingers);
        Assert.True(frame.AnyConfident);
        Assert.True(frame.PhysicalButtonDown);
    }

    [Fact]
    public void IdleZeroContactPacket_DoesNotEmitFalseLiftFrame()
    {
        var asm = new TouchpadFrameAssembler();

        // Stray idle or button-only packet when no contacts are pending
        Assert.False(asm.BeginPacket(contactCount: 0, physicalButtonInPacket: false));
        Assert.False(asm.HasPendingContacts);
    }

    [Fact]
    public void TouchpadWithoutConfidenceCapability_DefaultsAnyConfidentToTrue()
    {
        var asm = new TouchpadFrameAssembler();

        Assert.True(asm.BeginPacket(contactCount: 1, physicalButtonInPacket: false));
        asm.AddContact(tip: true, confident: false);

        Assert.True(asm.TryCompleteFrame(hasConfidenceCap: false, out var frame));
        Assert.Equal(1, frame.ActiveFingers);
        Assert.True(frame.AnyConfident);
    }
}
