using System.Runtime.CompilerServices;
using System.Windows;
using SequenceTIFFPlugin.Localization;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Settings;

namespace SequenceTIFFPlugin;

/// <summary>
/// 通常のファイル選択UIに、親の図形アイテムとの同期処理を追加します。
/// </summary>
/// <remarks>
/// アイテムの長さとContentOffsetは、ユーザーがファイル選択UIで素材を選び終えたとき（EndEdit）にだけ更新します。
/// Undo/RedoはFirstFileのsetterを直接呼ぶため、setterで更新すると履歴の復元中に別の値を書き込んでしまいます。
/// </remarks>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class SequenceTiffFileSelectorAttribute : FileSelectorAttribute
{
    private readonly ConditionalWeakTable<FileSelector, BindingState> states = new();

    public SequenceTiffFileSelectorAttribute()
        : base(FileGroupType.ImageItem)
    {
        CustomFilterName = nameof(Resource.TiffFilterName);
        CustomFilterValue = "*.tif;*.tiff";
        ResourceType = typeof(Resource);
    }

    public override FrameworkElement Create()
    {
        var control = base.Create();
        if (control is FileSelector selector)
        {
            states.AddOrUpdate(selector, new BindingState());
            selector.BeginEdit += SelectorBeginEdit;
            selector.EndEdit += SelectorEndEdit;
        }

        return control;
    }

    public override void SetBindings(FrameworkElement control, ItemProperty[] itemProperties)
    {
        var parameters = itemProperties
            .Where(x => x.PropertyOwner is SequenceTiffShapeParameter)
            .ToArray();

        foreach (var property in parameters)
            ((SequenceTiffShapeParameter)property.PropertyOwner).AttachOwner(property.Item);

        if (control is FileSelector selector)
        {
            var state = states.GetOrCreateValue(selector);
            state.Parameters = parameters.Select(x => (SequenceTiffShapeParameter)x.PropertyOwner).ToArray();
            state.CaptureOldValues();
        }

        base.SetBindings(control, itemProperties);
    }

    public override void ClearBindings(FrameworkElement control)
    {
        if (control is FileSelector selector && states.TryGetValue(selector, out var state))
        {
            state.Parameters = [];
            state.OldValues = [];
        }

        base.ClearBindings(control);
    }

    private void SelectorBeginEdit(object? sender, EventArgs e)
    {
        if (sender is FileSelector selector && states.TryGetValue(selector, out var state))
            state.CaptureOldValues();
    }

    private void SelectorEndEdit(object? sender, EventArgs e)
    {
        if (sender is not FileSelector selector || !states.TryGetValue(selector, out var state))
            return;

        for (var i = 0; i < state.Parameters.Length; i++)
        {
            var oldValue = i < state.OldValues.Length ? state.OldValues[i] : string.Empty;
            state.Parameters[i].OnFileSelectionCommitted(string.IsNullOrWhiteSpace(oldValue));
        }

        state.CaptureOldValues();
    }

    private sealed class BindingState
    {
        public SequenceTiffShapeParameter[] Parameters { get; set; } = [];

        public string[] OldValues { get; set; } = [];

        public void CaptureOldValues()
            => OldValues = Parameters.Select(x => x.FirstFile).ToArray();
    }
}
