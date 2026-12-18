using System;

namespace Splitscreen_Ultimate.UI.Input;

public enum MenuAction { None, Up, Down, Left, Right, Confirm, Back }

/// <summary>Per-device neutral latch and repeat; SDL IDs never become player identities.</summary>
public sealed class MenuPadState
{
    private bool armed, confirm, back;
    private MenuAction direction;
    private long repeatAt;
    public MenuAction Update(float x, float y, bool a, bool b, long now)
    {
        if (!armed) {
            armed = Math.Abs(x) < .35f && Math.Abs(y) < .35f && !a && !b;
            return MenuAction.None;
        }
        var next = Math.Max(Math.Abs(x), Math.Abs(y)) < (direction == MenuAction.None ? .55f : .35f) ? MenuAction.None :
            Math.Abs(x) > Math.Abs(y) ? (x < 0 ? MenuAction.Left : MenuAction.Right) : (y < 0 ? MenuAction.Up : MenuAction.Down);
        MenuAction result = MenuAction.None;
        if (a && !confirm) result = MenuAction.Confirm;
        else if (b && !back) result = MenuAction.Back;
        else if (next != MenuAction.None && (next != direction || now >= repeatAt)) {
            result = next; repeatAt = now + (next == direction ? 100 : 350);
        }
        confirm = a; back = b; direction = next;
        return result;
    }
}
