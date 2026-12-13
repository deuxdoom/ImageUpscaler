namespace ImageUpscaler.UI;

internal sealed record BatchProgress(int Finished, int Total, double Fraction, TimeSpan? Remaining)
{
    public static BatchProgress Measure(IReadOnlyList<ImageJob> targets, TimeSpan elapsed, int started = int.MaxValue)
    {
        if (targets.Count == 0) return new(0, 0, 0, null);
        static double Pixels(ImageJob job) => (double)job.Info.Width * job.Info.Height;
        static double FractionOf(ImageJob job) => job.Status is JobStatus.Done or JobStatus.Failed ? 1
            : job.Status == JobStatus.Processing ? Math.Clamp(job.Progress, 0, 1) : 0;
        var finished = 0;
        double fraction = 0, sampledPixels = 0, sampledSeconds = 0, remainingPixels = 0;
        for (var i = 0; i < targets.Count; i++)
        {
            var job = targets[i];
            var part = i < started ? FractionOf(job) : 0;
            fraction += part;
            remainingPixels += Pixels(job) * (1 - part);
            if (i >= started || job.Status is not (JobStatus.Done or JobStatus.Failed)) continue;
            finished++;
            if (job.Status != JobStatus.Done || job.Result is null) continue;
            sampledPixels += Pixels(job);
            sampledSeconds += job.Result.Elapsed.TotalSeconds;
        }
        TimeSpan? remaining = null;
        if (elapsed.TotalSeconds >= 3 && sampledPixels > 0)
        {
            var seconds = remainingPixels * sampledSeconds / sampledPixels;
            remaining = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, TimeSpan.FromDays(365).TotalSeconds));
        }
        return new(finished, targets.Count, fraction / targets.Count, remaining);
    }
}

internal enum BatchScope { All, Selected, Unfinished }
