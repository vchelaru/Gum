using System;

namespace Gum.Lottie;

internal static class KeyframeIndex
{
    /// <summary>The last keyframe at or before a time, or -1 when the time is before the first one.</summary>
    public static int Find<T>(T[] keyframes, Func<T, float> getTime, float time)
    {
        int low = 0;
        int high = keyframes.Length - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (getTime(keyframes[middle]) <= time)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }
        return high;
    }
}
