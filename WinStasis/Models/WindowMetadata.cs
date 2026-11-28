namespace WinStasis.Models
{
    /// <summary>
    /// Pure domain snapshot of OS window structural attributes used by <see cref="Classification.WindowClassifier"/>.
    /// </summary>
    public readonly record struct WindowMetadata(
        bool IsAlive,
        bool IsVisible,
        string Title,
        string ProcessName,
        long Style,
        long ExStyle,
        bool HasOwner,
        bool HasExternalRootOwner,
        int CloakedFlags,
        int Width,
        int Height
    );
}
