using CounterStrikeSharp.API;
using Cs2Menus;

namespace AstraSkins;

internal sealed class PanoramaMenu : IDisposable
{
    private readonly Cs2MenusBridge _bridge;
    private readonly Dictionary<int, Cs2Menu> _menus = new();

    private PanoramaMenu(Cs2MenusBridge bridge)
    {
        _bridge = bridge;
    }

    public static PanoramaMenu? TryCreate()
    {
        if (!Cs2MenusBridge.LoadDefault())
        {
            return null;
        }

        var bridge = new Cs2MenusBridge();
        if (bridge.Available)
        {
            return new PanoramaMenu(bridge);
        }

        bridge.Dispose();
        return null;
    }

    public bool Show(int slot, string title, IReadOnlyList<MenuOption> options, int cursor, float timeout,
        string? backLabel, string emptyLabel, Action<int> onSelect, Action onClose)
    {
        // cs2menus calls us from inside its menu dispatch. Modify or destroy a
        // menu on the next frame, after dispatch has finished.
        var offset = backLabel is null ? 0 : 1;
        var menu = _bridge.CreateMenu(MenuType.Panorama, title, (source, viewer, item) =>
        {
            Server.NextFrame(() =>
            {
                if (viewer == slot && _bridge.GetActiveMenu(slot) == source)
                {
                    onSelect(item - offset);
                }
            });
        });
        try
        {
            menu.SetForceType().SetCloseOnSelect(false).SetExitButton(true).SetStartItem(cursor + offset);
            menu.Ended += (source, viewer, _) =>
            {
                if (viewer == slot && _menus.GetValueOrDefault(slot) == source)
                {
                    Server.NextFrame(() =>
                    {
                        if (_menus.GetValueOrDefault(slot) == source && _bridge.GetActiveMenu(slot) != source)
                        {
                            onClose();
                        }
                    });
                }
            };

            if (backLabel is not null)
            {
                menu.AddItem(backLabel);
            }

            if (options.Count == 0)
            {
                menu.AddItem(emptyLabel, disabled: true);
            }

            foreach (var option in options)
            {
                menu.AddItem(option.IsSelected ? $"✓ {option.Label}" : option.Label);
            }

            if (!menu.Display(slot, timeout))
            {
                return false;
            }

            // The native renderer can offer HTML or chat when the Workshop
            // interface isn't available. In that case use AstraSkins' WASD UI.
            if (Cs2MenusBridge.GetActiveType(slot) != MenuType.Panorama)
            {
                return false;
            }

            Close(slot);
            _menus[slot] = menu;
            return true;
        }
        finally
        {
            if (_menus.GetValueOrDefault(slot) != menu)
            {
                menu.Dispose();
            }
        }
    }

    public void Close(int slot)
    {
        if (_menus.Remove(slot, out var menu))
        {
            menu.Dispose();
        }
    }

    public void Dispose()
    {
        _menus.Clear();
        _bridge.Dispose();
    }
}
