using MapEditorLibrary.Misc;
using Rampastring.XNAUI.Input;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TSMapEditor.UI;

public static class UIHelpers
{
    public static T GetScrollItem<T>(List<T> list, T current, Cursor cursor, bool allowSelectionIfNull)
    {
        if (current == null)
        {
            if (list.Count > 0 && allowSelectionIfNull)
            {
                return current;
            }

            return default(T);
        }

        int index = list.IndexOf(current);

        // Check for possible error condition
        if (index < 0)
        {
            return default(T);
        }

        if (index > 0 && cursor.ScrollWheelValue > 0)
        {
            return list[index - 1];
        }

        if (index < list.Count - 1 && cursor.ScrollWheelValue < 0)
        {
            return list[index + 1];
        }

        return current;
    }

    public static void AddColorOptionsToDropDown(NamedColor[] colors, XNADropDown dropDown)
    {
        foreach (var supportedColor in colors)
        {
            dropDown.AddItem(new XNADropDownItem()
            {
                Text = Translate("NamedColors." + supportedColor.Name, supportedColor.Name),
                TextColor = supportedColor.Value,
                Tag = supportedColor.Name
            });
        }
    }

    public static void AutoAssignTextBoxNextControls(XNAControl parentControl)
    {
        var textBoxes = parentControl.Children.OfType<XNATextBox>().ToList();

        for (int i = 0; i < textBoxes.Count; i++)
        {
            var box = textBoxes[i];

            if (box.NextControl != null)
                continue;

            var next = FindStartingFromIndex(textBoxes, i + 1, tb => tb.PreviousControl == null && tb.Y == box.Y);

            if (next == null)
                next = FindStartingFromIndex(textBoxes, i + 1, tb => tb.Y > box.Y);

            if (next != null)
            {
                box.NextControl = next;
                next.PreviousControl = box;
            }
        }
    }

    private static T FindStartingFromIndex<T>(List<T> list, int startIndex, Func<T, bool> predicate)
    {
        for (int i = startIndex; i < list.Count; i++)
        {
            if (predicate(list[i]))
                return list[i];
        }

        return default;
    }
}
