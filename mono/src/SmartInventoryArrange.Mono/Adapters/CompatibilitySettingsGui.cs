using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;

namespace SmartInventoryArrange;

internal sealed partial class UnifiedSettingsGui
{
    private bool _diagnosticsCopied;
    private static ConflictClue[]? _measuredClues;
    private static string[][] _clueLines=Array.Empty<string[]>();
    private static int _revision;
    private static float _clueTop,_clueScale;
    private static bool _clueChinese,_clueRussian;

    private void MeasureClues(float scale)
    {
        var clues=RuntimeConflictEvidence.Snapshot;
        if(_revision==GroupPlacementGuard.Revision&&ReferenceEquals(clues,_measuredClues)&&scale==_clueScale&&Chinese==_clueChinese&&GameLanguage.Russian==_clueRussian)return;
        _revision=GroupPlacementGuard.Revision;
        var additional=GroupPlacementGuard.Lines().ToArray();
        var wrapped=new string[clues.Length+additional.Length][];
        for(int i=0;i<additional.Length;i++)wrapped[clues.Length+i]=UiLines(additional[i],ChildWidth).ToArray();
        for(int i=0;i<clues.Length;i++)wrapped[i]=UiLines(clues[i].Summary.Current,ChildWidth).ToArray();
        _clueLines=wrapped;_measuredClues=clues;_clueScale=scale;_clueChinese=Chinese;_clueRussian=GameLanguage.Russian;
    }
    private static IEnumerable<string> CompatibilityLines(CompatDiagnostic d)
    {
        yield return CompatibilityMessages.Summary(d).Current;
        yield return CompatibilityMessages.MemberLine(d);
        yield return CompatibilityMessages.AffectedLine(d.Feature);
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
        _clueTop=y;
        foreach(var lines in _clueLines)y+=lines.Length*DescriptionLine+OptionGap;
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
        float y=_clueTop;
        foreach(var lines in _clueLines)
        {
            foreach(var line in lines)
            {
                Label(Local(ChildX,y,ChildWidth,DescriptionLine),line,Muted,_heading);
                y+=DescriptionLine;
            }
            y+=OptionGap;
        }
        Control(SettingsAction.CopyDiagnostics,_diagnosticsCopied?CompatibilityMessages.Copied.Current:CompatibilityMessages.CopyLabel.Current);
    }

    private void CopyDiagnostics()
    {
        GUIUtility.systemCopyBuffer=CompatibilityMessages.CopyText(StartupCompatibility.Diagnostics.OrderBy(d=>d.Feature));
        _diagnosticsCopied=true;
    }
}
