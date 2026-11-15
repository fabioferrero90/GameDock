using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GameDock;

/// <summary>
/// StackPanel che non viene ritagliato al suo spazio di impaginazione. Quando le icone sono più lunghe
/// della dock, WPF taglierebbe la lista prima della traslazione di scorrimento e le icone nascoste non
/// comparirebbero mai: il ritaglio lo fa invece la dock (DockRoot.Clip), dopo lo scorrimento.
/// </summary>
public class NoClipStackPanel : StackPanel
{
    protected override Geometry? GetLayoutClip(Size layoutSlotSize) => null;
}
