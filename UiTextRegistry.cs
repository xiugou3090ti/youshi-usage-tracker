using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace YouShi;

/// <summary>
/// Remembers the source text of static XAML controls so a live language switch can retranslate
/// them without hard-coding dozens of element names. Dynamic text is rewritten by the window.
/// </summary>
internal sealed class UiTextRegistry
{
    private readonly List<(DependencyObject Target, DependencyProperty Property, string Original)> _entries = new();

    public UiTextRegistry(DependencyObject root)
    {
        Register(root);
    }

    private void Register(DependencyObject node)
    {
        Capture(node, TextBlock.TextProperty);
        Capture(node, Run.TextProperty);
        Capture(node, ContentControl.ContentProperty);
        Capture(node, HeaderedContentControl.HeaderProperty);
        Capture(node, Window.TitleProperty);
        Capture(node, ToolTipService.ToolTipProperty);

        if (node is TextBlock textBlock)
        {
            foreach (var inline in textBlock.Inlines)
            {
                if (inline is Run run) Capture(run, Run.TextProperty);
            }
        }

        foreach (var child in LogicalTreeHelper.GetChildren(node))
        {
            if (child is DependencyObject childObject) Register(childObject);
        }
    }

    private void Capture(DependencyObject target, DependencyProperty property)
    {
        if (target.GetValue(property) is not string text || !ContainsHan(text)) return;
        _entries.Add((target, property, text));
    }

    public void Apply()
    {
        foreach (var entry in _entries)
        {
            entry.Target.SetValue(entry.Property, Loc.T(entry.Original));
        }
    }

    public static bool ContainsHan(string text)
    {
        foreach (var ch in text)
        {
            if (ch >= '\u3400' && ch <= '\u9FFF') return true;
            if (ch >= '\uF900' && ch <= '\uFAFF') return true;
        }
        return false;
    }
}
