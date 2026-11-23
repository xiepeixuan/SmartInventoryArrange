using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;

namespace SmartInventoryArrange;

internal sealed partial class UnifiedSettingsGui
{
    private bool _diagnosticsCopied;
    private static IEnumerable<string> CompatibilityLines(CompatDiagnostic d)
    {
        yield return CompatibilityMessages.Summary(d).Current;
        yield return CompatibilityMessages.MemberLine(d);
        yield return CompatibilityMessages.AffectedLine(d.Feature);
        yield return CompatibilityMessages.OwnersLine(d);
    }

    private static float LayoutCompatibility(float y,Func<string,float,float> height,Func<string,float> width)
    {
        foreach(var d in StartupCompatibility.Diagnostics.OrderBy(d=>d.Feature))
        {
            _view[$"compat-{d.Feature}"]=new(Padding,y,ContentWidth,RowHeight);
            y+=RowHeight+HintGap;
            int line=0;
            foreach(string text in CompatibilityLines(d))
            {
                if(text.Length==0)continue;
                float h=height(text,ChildWidth);
                _view[$"compat-{d.Feature}-{line++}"]=new(ChildX,y,ChildWidth,h);
                y+=h;
            }
            y+=OptionGap;
        }
        float controlWidth=Math.Max(width(CompatibilityMessages.CopyLabel.Current),width(CompatibilityMessages.Copied.Current))+2*ButtonPadding;
        _mainBounds[SettingsAction.CopyDiagnostics]=new(Padding,y,Math.Min(ContentWidth,controlWidth),SelectHeight);
        return y+SelectHeight;
    }

    private void DrawCompatibility()
    {
        if(!_view.TryGetValue("compatibility-group",out var group))return;
        GroupAt(Local(group.x,group.y,group.width,group.height),CompatibilityMessages.Heading.Current,MainScale);
        foreach(var d in StartupCompatibility.Diagnostics.OrderBy(d=>d.Feature))
        {
            // If an issue occurred after the last layout, wait for its next repaint.
            if(!_view.ContainsKey($"compat-{d.Feature}"))continue;
            ViewLabel($"compat-{d.Feature}",CompatibilityMessages.Feature(d.Feature).Current,TextColor);
            int line=0;
            foreach(string text in CompatibilityLines(d))
                if(text.Length>0)Hint($"compat-{d.Feature}-{line++}",text);
        }
        Control(SettingsAction.CopyDiagnostics,_diagnosticsCopied?CompatibilityMessages.Copied.Current:CompatibilityMessages.CopyLabel.Current);
    }

    private void CopyDiagnostics()
    {
        GUIUtility.systemCopyBuffer=CompatibilityMessages.CopyText(StartupCompatibility.Diagnostics.OrderBy(d=>d.Feature));
        _diagnosticsCopied=true;
    }
}
