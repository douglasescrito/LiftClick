namespace LiftClick.Core;

public readonly record struct TouchpadFrame(
    int ActiveFingers,
    bool AnyConfident,
    bool PhysicalButtonDown);

/// <summary>
/// Assembles Windows Precision Touchpad HID frames across both:
/// - Parallel mode (all contacts in a single HID report), and
/// - Hybrid mode (contacts split across multiple sequential reports where only the first carries ContactCount > 0).
/// </summary>
public sealed class TouchpadFrameAssembler
{
    private int _remainingContacts;
    private int _frameTips;
    private bool _frameAnyConfident;
    private bool _framePhysicalButton;

    public bool HasPendingContacts => _remainingContacts > 0;

    public void Reset()
    {
        _remainingContacts = 0;
        _frameTips = 0;
        _frameAnyConfident = false;
        _framePhysicalButton = false;
    }

    /// <summary>
    /// Starts or continues a frame for the current HID packet.
    /// Returns false if this packet has no pending contacts to read (e.g. idle ContactCount == 0).
    /// </summary>
    public bool BeginPacket(int contactCount, bool physicalButtonInPacket)
    {
        if (contactCount > 0)
        {
            _remainingContacts = contactCount;
            _frameTips = 0;
            _frameAnyConfident = false;
            _framePhysicalButton = false;
        }

        if (physicalButtonInPacket)
        {
            _framePhysicalButton = true;
        }

        return _remainingContacts > 0;
    }

    public void AddContact(bool tip, bool confident)
    {
        if (_remainingContacts <= 0) return;

        if (tip)
        {
            _frameTips++;
            if (confident) _frameAnyConfident = true;
        }

        _remainingContacts--;
    }

    public bool TryCompleteFrame(bool hasConfidenceCap, out TouchpadFrame frame)
    {
        if (_remainingContacts > 0)
        {
            frame = default;
            return false;
        }

        frame = new TouchpadFrame(
            ActiveFingers: _frameTips,
            AnyConfident: !hasConfidenceCap || _frameAnyConfident,
            PhysicalButtonDown: _framePhysicalButton);

        _frameTips = 0;
        _frameAnyConfident = false;
        _framePhysicalButton = false;
        return true;
    }
}
