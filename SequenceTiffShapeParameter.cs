using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using SequenceTIFFPlugin.Localization;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Shape;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Settings;

namespace SequenceTIFFPlugin;

internal sealed class SequenceTiffShapeParameter : ShapeParameterBase
{
    private string firstFile = string.Empty;
    private int page = 1;
    private int playbackStart = 1;
    private int frameRate = 30;
    private bool isLooped;
    private int loopEndFrame;
    private int loopOriginFrame = 1;
    private bool timelineMetadataInitialized;
    private int timelineAnchorFrame;
    private bool synchronizingFromOwner;
    private WeakReference<object>? ownerReference;
    private INotifyPropertyChanged? notifyingOwner;

    // YMM4が左端の移動でContentOffsetを0へ丸めたことを検出するため、直前に観測したアイテムの状態です。
    private int observedFrame;
    private int observedLength;
    private TimeSpan observedContentOffset;
    private int pendingHeadMoveFrames;
    private int confirmedHeadMoveFrames;

    public SequenceTiffShapeParameter(SharedDataStore? sharedData)
        : base(sharedData)
    {
    }

    // プロジェクトファイルからの復元に必要です。
    public SequenceTiffShapeParameter()
        : this(null)
    {
    }

    [Display(
        Name = nameof(Resource.FirstFileName),
        Order = 0,
        Description = nameof(Resource.FirstFileDescription),
        ResourceType = typeof(Resource))]
    [SequenceTiffFileSelector]
    public string FirstFile
    {
        get => firstFile;
        set
        {
            var normalizedValue = value ?? string.Empty;
            var wasEmpty = string.IsNullOrWhiteSpace(firstFile);
            if (Set(ref firstFile, normalizedValue))
                OnFileSelectionCommitted(wasEmpty);
        }
    }

    [Display(
        Name = nameof(Resource.PageName),
        Order = 1,
        Description = nameof(Resource.PageDescription),
        ResourceType = typeof(Resource))]
    [TextBoxSlider("F0", nameof(Resource.PageUnit), 1, 100, ResourceType = typeof(Resource))]
    [DefaultValue(1)]
    [Range(1, int.MaxValue)]
    public int Page
    {
        get => page;
        set => Set(ref page, Math.Max(1, value));
    }

    [Display(
        Name = nameof(Resource.PlaybackStartName),
        Order = 2,
        Description = nameof(Resource.PlaybackStartDescription),
        ResourceType = typeof(Resource))]
    [TextBoxSlider("F0", nameof(Resource.FrameUnit), 1, 1000, ResourceType = typeof(Resource))]
    [DefaultValue(1)]
    [Range(1, int.MaxValue)]
    public int PlaybackStart
    {
        get => playbackStart;
        set
        {
            if (Set(ref playbackStart, Math.Max(1, value)) && !synchronizingFromOwner)
            {
                LoopOriginFrame = playbackStart;
                UpdateOwnerContentOffset();
            }
        }
    }

    [Display(
        Name = nameof(Resource.FrameRateName),
        Order = 3,
        Description = nameof(Resource.FrameRateDescription),
        ResourceType = typeof(Resource))]
    [TextBoxSlider("F0", nameof(Resource.FpsUnit), 1, 120, ResourceType = typeof(Resource))]
    [DefaultValue(30)]
    [Range(1, 240)]
    public int FrameRate
    {
        get => frameRate;
        set
        {
            if (Set(ref frameRate, Math.Clamp(value, 1, 240)))
                UpdateOwnerContentOffset();
        }
    }

    [Display(
        Name = nameof(Resource.LoopName),
        Order = 4,
        Description = nameof(Resource.LoopDescription),
        ResourceType = typeof(Resource))]
    [ToggleSlider]
    [DefaultValue(false)]
    public bool IsLooped
    {
        get => isLooped;
        set
        {
            if (!Set(ref isLooped, value))
                return;

            // ループ開始はユーザーが指定した再生開始位置（LoopOriginFrame）のままにします。
            // 分割で進んだPlaybackStartを使うと、後半のアイテムが分割位置からしか繰り返さなくなるためです。
            UpdateOwnerContentOffset();
        }
    }

    [Display(
        Name = nameof(Resource.LoopEndFrameName),
        Order = 5,
        Description = nameof(Resource.LoopEndFrameDescription),
        ResourceType = typeof(Resource))]
    [TextBoxSlider("F0", nameof(Resource.FrameUnit), 0, 1000, ResourceType = typeof(Resource))]
    [DefaultValue(0)]
    [Range(0, int.MaxValue)]
    public int LoopEndFrame
    {
        get => loopEndFrame;
        set
        {
            if (Set(ref loopEndFrame, Math.Max(0, value)))
                UpdateOwnerContentOffset();
        }
    }

    // ShapeItemはContentLengthを公開しないため、素材終端と分割位置を同期するための内部状態。
    // publicプロパティにして、YMM4のプロジェクトJSONへ保存・複製されるようにします。
    [Browsable(false)]
    public bool TimelineMetadataInitialized
    {
        get => timelineMetadataInitialized;
        set => timelineMetadataInitialized = value;
    }

    [Browsable(false)]
    public int TimelineAnchorFrame
    {
        get => timelineAnchorFrame;
        set => timelineAnchorFrame = value;
    }

    // ユーザーが最後に指定した再生開始位置です。分割では進まないため、ループ開始に使います。
    [Browsable(false)]
    public int LoopOriginFrame
    {
        get => loopOriginFrame;
        set => loopOriginFrame = Math.Max(1, value);
    }

    public override IShapeSource CreateShapeSource(IGraphicsDevicesAndContext devices)
        => new SequenceTiffShapeSource(devices, this);

    public override IEnumerable<string> CreateMaskExoFilter(
        int keyFrameIndex,
        ExoOutputDescription desc,
        ShapeMaskExoOutputDescription shapeMaskDesc)
        => [];

    public override IEnumerable<string> CreateShapeItemExoFilter(
        int keyFrameIndex,
        ExoOutputDescription desc)
        => [];

    protected override IEnumerable<IAnimatable> GetAnimatables() => [];

    protected override void LoadSharedData(SharedDataStore store)
    {
        var data = store.Load<SharedData>();
        if (data is null)
            return;

        FirstFile = data.FirstFile;
        Page = data.Page;
        PlaybackStart = data.PlaybackStart;
        FrameRate = data.FrameRate;
        IsLooped = data.IsLooped;
        LoopEndFrame = data.LoopEndFrame;
        LoopOriginFrame = data.LoopOriginFrame;
    }

    protected override void SaveSharedData(SharedDataStore store)
        => store.Save(new SharedData(
            FirstFile,
            Page,
            PlaybackStart,
            FrameRate,
            IsLooped,
            LoopEndFrame,
            LoopOriginFrame));

    internal int CurrentTimelineFrameRate => videoFPS > 0 ? videoFPS : 30;

    internal void AttachOwner(object owner)
    {
        if (!SequenceTiffItemCoordinator.IsSupportedOwner(owner))
            return;

        if (ownerReference?.TryGetTarget(out var oldOwner) == true && ReferenceEquals(oldOwner, owner))
        {
            CaptureOwnerState(owner);
            SynchronizeFromOwner();
            return;
        }

        if (notifyingOwner is not null)
            notifyingOwner.PropertyChanged -= OwnerPropertyChanged;

        ownerReference = new WeakReference<object>(owner);
        notifyingOwner = owner as INotifyPropertyChanged;
        if (notifyingOwner is not null)
            notifyingOwner.PropertyChanged += OwnerPropertyChanged;

        CaptureOwnerState(owner);

        if (string.IsNullOrWhiteSpace(FirstFile))
        {
            TimelineAnchorFrame = SequenceTiffItemCoordinator.GetFrame(owner);
            return;
        }

        if (TimelineMetadataInitialized)
        {
            SynchronizeFromOwner();
        }
        else
        {
            // 旧バージョンで保存したアイテムには内部情報がないため、長さは変えずに初期化します。
            TimelineAnchorFrame = SequenceTiffItemCoordinator.GetFrame(owner);
            TimelineMetadataInitialized = true;
            UpdateOwnerContentOffset();
        }
    }

    internal void OnFileSelectionCommitted(bool wasEmpty)
    {
        if (!TryGetOwner(out var owner))
            return;

        if (string.IsNullOrWhiteSpace(FirstFile))
        {
            TimelineMetadataInitialized = false;
            TimelineAnchorFrame = SequenceTiffItemCoordinator.GetFrame(owner);
            SequenceTiffItemCoordinator.SetContentOffset(owner, TimeSpan.Zero);
            observedContentOffset = SequenceTiffItemCoordinator.GetContentOffset(owner);
            return;
        }

        var fileCount = SequenceFileResolver.Resolve(FirstFile).Count;
        if (fileCount <= 0)
            return;

        TimelineAnchorFrame = SequenceTiffItemCoordinator.GetFrame(owner);
        TimelineMetadataInitialized = true;
        UpdateOwnerContentOffset(fileCount);

        // 空欄から初めて素材を指定した時だけ、自動的に全素材分の長さへ合わせます。
        if (wasEmpty)
        {
            var length = SequenceTimelineMath.GetItemLength(
                fileCount,
                CurrentTimelineFrameRate,
                FrameRate);
            SequenceTiffItemCoordinator.SetLength(owner, length);
        }
    }

    internal int GetEffectivePlaybackStart(TimelineItemSourceDescription description, int fileCount)
    {
        if (TryGetOwner(out var owner) && TimelineMetadataInitialized)
        {
            return SequenceTimelineMath.GetPlaybackStart(
                SequenceTiffItemCoordinator.GetContentOffset(owner),
                GetContentEndFrame(fileCount),
                FrameRate);
        }

        if (!TimelineMetadataInitialized)
            return PlaybackStart;

        var itemTimelineFrame = description.TimelinePosition.Frame - description.ItemPosition.Frame;
        return SequenceTimelineMath.AdvancePlaybackStart(
            PlaybackStart,
            itemTimelineFrame - TimelineAnchorFrame,
            description.FPS,
            FrameRate);
    }

    private void OwnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is null || synchronizingFromOwner)
            return;

        // 図形の種類を変えた後は、このパラメータはもうアイテムのものではないため何もしません。
        // Undoで元の種類に戻ると同じインスタンスが戻ってくるため、購読は続けておきます。
        if (!SequenceTiffItemCoordinator.IsCurrentShapeParameter(sender, this))
            return;

        if (e.PropertyName == "ShapeParameter")
        {
            // 外れていた間にアイテムが変わっている可能性があるため、今の状態を基準にし直します。
            CaptureOwnerState(sender);
            return;
        }

        if (string.IsNullOrEmpty(e.PropertyName))
        {
            // どの値が変わったか分からないため、左端の移動は追跡せずに現在の状態を基準にします。
            CaptureOwnerState(sender);
            TimelineAnchorFrame = observedFrame;
            SynchronizeFromOwner();
            return;
        }

        switch (e.PropertyName)
        {
            case "Frame":
            {
                var frame = SequenceTiffItemCoordinator.GetFrame(sender);
                pendingHeadMoveFrames = frame - observedFrame;
                confirmedHeadMoveFrames = 0;
                observedFrame = frame;
                TimelineAnchorFrame = frame;
                break;
            }
            case "Length":
            {
                // YMM4は左端を動かすとき、Frame、Length、ContentOffsetの順に変更します。
                // Frameが増えた分だけLengthが減った場合を左端の移動とみなします。
                var length = SequenceTiffItemCoordinator.GetLength(sender);
                if (pendingHeadMoveFrames != 0 && observedLength - length == pendingHeadMoveFrames)
                    confirmedHeadMoveFrames = pendingHeadMoveFrames;
                pendingHeadMoveFrames = 0;
                observedLength = length;
                break;
            }
            case "ContentOffset":
            case "ContentSeparations":
                SynchronizeFromOwner();
                break;
        }
    }

    private void CaptureOwnerState(object owner)
    {
        observedFrame = SequenceTiffItemCoordinator.GetFrame(owner);
        observedLength = SequenceTiffItemCoordinator.GetLength(owner);
        observedContentOffset = SequenceTiffItemCoordinator.GetContentOffset(owner);
        pendingHeadMoveFrames = 0;
        confirmedHeadMoveFrames = 0;
    }

    private void SynchronizeFromOwner()
    {
        if (!TryGetOwner(out var owner) || !TimelineMetadataInitialized)
            return;

        var ownerOffset = SequenceTiffItemCoordinator.GetContentOffset(owner);

        // ContentOffsetが変わった通知でだけ、直前の左端の移動を使います。
        var headMoveFrames = 0;
        if (ownerOffset != observedContentOffset)
        {
            headMoveFrames = confirmedHeadMoveFrames;
            confirmedHeadMoveFrames = 0;
        }

        var fileCount = SequenceFileResolver.Resolve(FirstFile).Count;
        if (fileCount <= 0)
        {
            observedContentOffset = ownerOffset;
            return;
        }

        var contentEndFrame = GetContentEndFrame(fileCount);
        var offset = ownerOffset;
        if (headMoveFrames != 0)
        {
            var currentFrame = SequenceTiffItemCoordinator.GetFrame(owner);
            offset = SequenceTimelineMath.RestoreClampedContentOffset(
                observedContentOffset,
                ownerOffset,
                currentFrame - headMoveFrames,
                currentFrame,
                CurrentTimelineFrameRate,
                contentEndFrame,
                FrameRate) ?? ownerOffset;
        }

        var start = SequenceTimelineMath.GetPlaybackStart(offset, contentEndFrame, FrameRate);

        if (IsLooped)
        {
            var normalizedStart = SequenceFrameMapper.NormalizeLoopFrame(
                start,
                fileCount,
                LoopOriginFrame,
                LoopEndFrame);
            offset = SequenceTimelineMath.ShiftContentOffset(offset, normalizedStart - start, FrameRate);
            start = normalizedStart;
        }

        synchronizingFromOwner = true;
        try
        {
            SetWithoutUndoRedo(ref playbackStart, start, nameof(PlaybackStart));
            TimelineAnchorFrame = SequenceTiffItemCoordinator.GetFrame(owner);
            if (offset != ownerOffset)
                SequenceTiffItemCoordinator.SetContentOffset(owner, offset);
        }
        finally
        {
            synchronizingFromOwner = false;
        }

        observedContentOffset = SequenceTiffItemCoordinator.GetContentOffset(owner);
    }

    private void UpdateOwnerContentOffset(int? knownFileCount = null)
    {
        if (!TryGetOwner(out var owner) || string.IsNullOrWhiteSpace(FirstFile))
            return;

        var fileCount = knownFileCount ?? SequenceFileResolver.Resolve(FirstFile).Count;
        if (fileCount <= 0)
            return;

        TimelineMetadataInitialized = true;
        var offset = SequenceTimelineMath.GetContentOffset(
            PlaybackStart,
            GetContentEndFrame(fileCount),
            FrameRate);

        synchronizingFromOwner = true;
        try
        {
            SequenceTiffItemCoordinator.SetContentOffset(owner, offset);
        }
        finally
        {
            synchronizingFromOwner = false;
        }

        observedContentOffset = SequenceTiffItemCoordinator.GetContentOffset(owner);
    }

    private int GetContentEndFrame(int fileCount)
        => IsLooped
            ? SequenceFrameMapper.GetLoopEndFrame(fileCount, LoopOriginFrame, LoopEndFrame)
            : fileCount;

    private bool TryGetOwner(out object owner)
    {
        // 図形の種類を変えた後の古いパラメータからは、アイテムの値を読み書きしません。
        if (ownerReference?.TryGetTarget(out var target) == true
            && SequenceTiffItemCoordinator.IsCurrentShapeParameter(target, this))
        {
            owner = target;
            return true;
        }

        owner = null!;
        return false;
    }

    private sealed class SharedData
    {
        public string FirstFile { get; }
        public int Page { get; }
        public int PlaybackStart { get; }
        public int FrameRate { get; }
        public bool IsLooped { get; }
        public int LoopEndFrame { get; }
        public int LoopOriginFrame { get; }

        public SharedData(
            string firstFile,
            int page,
            int playbackStart,
            int frameRate,
            bool isLooped,
            int loopEndFrame,
            int loopOriginFrame)
        {
            FirstFile = firstFile;
            Page = page;
            PlaybackStart = playbackStart;
            FrameRate = frameRate;
            IsLooped = isLooped;
            LoopEndFrame = loopEndFrame;
            LoopOriginFrame = loopOriginFrame;
        }
    }
}
