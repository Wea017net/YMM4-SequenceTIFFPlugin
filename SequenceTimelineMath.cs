namespace SequenceTIFFPlugin;

internal static class SequenceTimelineMath
{
    public static int GetItemLength(int fileCount, int timelineFrameRate, int sequenceFrameRate)
    {
        var timelineFps = Math.Max(1, timelineFrameRate);
        if (fileCount <= 0)
            return timelineFps;

        var sequenceFps = Math.Clamp(sequenceFrameRate, 1, 240);
        var numerator = (long)fileCount * timelineFps;
        var sequenceLength = (numerator + sequenceFps - 1) / sequenceFps;
        return (int)Math.Clamp(Math.Max(sequenceLength, timelineFps), 1L, int.MaxValue);
    }

    public static TimeSpan GetContentOffset(int playbackStart, int fileCount, int sequenceFrameRate)
    {
        if (fileCount <= 0)
            return TimeSpan.Zero;

        var sequenceFps = Math.Clamp(sequenceFrameRate, 1, 240);
        var sourceFrame = Math.Max(0L, (long)playbackStart - 1L);
        return TimeSpan.FromSeconds((sourceFrame - fileCount) / (double)sequenceFps);
    }

    public static int GetPlaybackStart(TimeSpan contentOffset, int fileCount, int sequenceFrameRate)
    {
        if (fileCount <= 0)
            return 1;

        var sequenceFps = Math.Clamp(sequenceFrameRate, 1, 240);
        var sourcePosition = (contentOffset.TotalSeconds + fileCount / (double)sequenceFps) * sequenceFps;
        // TimeSpanは100ns単位なので、フレーム境界の直前へ丸められた誤差だけを吸収します。
        var zeroBased = (long)Math.Floor(sourcePosition + 1e-4);
        return (int)Math.Clamp(zeroBased + 1L, 1L, int.MaxValue);
    }

    /// <summary>
    /// YMM4のFrameTime.FrameToTimeと同じ丸めで、フレーム数を時間へ変換します。
    /// </summary>
    public static TimeSpan FrameToTime(long frame, int frameRate)
    {
        var fps = Math.Max(1, frameRate);
        return TimeSpan.FromTicks(
            (long)Math.Round(frame * (double)TimeSpan.TicksPerSecond / fps, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// YMM4はアイテムの左端を動かすとき、ContentOffsetを0未満にせず0へ丸めます。
    /// このプラグインは素材終端を表すために負のContentOffsetを使うため、丸められた場合は本来の値を返します。
    /// 丸められていない場合はnullを返します。
    /// </summary>
    public static TimeSpan? RestoreClampedContentOffset(
        TimeSpan previousOffset,
        TimeSpan currentOffset,
        int previousFrame,
        int currentFrame,
        int timelineFrameRate,
        int contentEndFrame,
        int sequenceFrameRate)
    {
        if (currentOffset != TimeSpan.Zero || previousFrame == currentFrame || contentEndFrame <= 0)
            return null;

        var delta = FrameToTime(currentFrame, timelineFrameRate) - FrameToTime(previousFrame, timelineFrameRate);
        var expected = previousOffset + delta;
        if (expected >= TimeSpan.Zero)
            return null;

        // 素材の先頭より前までは戻さず、動画アイテムと同じく先頭から再生します。
        var earliest = GetContentOffset(1, contentEndFrame, sequenceFrameRate);
        return expected < earliest ? earliest : expected;
    }

    /// <summary>
    /// フレーム境界からのずれを保ったまま、ContentOffsetを連番のフレーム単位でずらします。
    /// </summary>
    public static TimeSpan ShiftContentOffset(TimeSpan offset, int sequenceFrames, int sequenceFrameRate)
        => sequenceFrames == 0
            ? offset
            : offset + FrameToTime(sequenceFrames, Math.Clamp(sequenceFrameRate, 1, 240));

    public static int AdvancePlaybackStart(
        int playbackStart,
        int elapsedTimelineFrames,
        int timelineFrameRate,
        int sequenceFrameRate)
    {
        var timelineFps = Math.Max(1, timelineFrameRate);
        var sequenceFps = Math.Clamp(sequenceFrameRate, 1, 240);
        var advanced = (long)Math.Max(0, elapsedTimelineFrames) * sequenceFps / timelineFps;
        return (int)Math.Clamp((long)Math.Max(1, playbackStart) + advanced, 1L, int.MaxValue);
    }
}
