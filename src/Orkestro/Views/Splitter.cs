using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace Orkestro;

/// <summary>The edge of the sidebar that is dragged to change its width.</summary>
public sealed partial class Splitter : Grid
{
    public Splitter()
    {
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
    }
}
