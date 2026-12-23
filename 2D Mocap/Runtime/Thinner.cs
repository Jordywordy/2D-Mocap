using System;
using System.Collections.Generic;

namespace Mocap2D
{
    /// <summary>Finds which keys a curve really needs.</summary>
    public static class Thinner
    {
        /// <summary>The numbers of the values to keep, so that straight lines between them are never further off than <paramref name="exact"/>.</summary>
        public static List<int> Keep(IList<float> values, float exact)
        {
            var keep = new bool[values.Count];
            var list = new List<int>();
            if (values.Count == 0) return list;
            keep[0] = keep[values.Count - 1] = true;
            var todo = new Stack<(int a, int b)>();
            todo.Push((0, values.Count - 1));
            while (todo.Count > 0)
            {
                var (a, b) = todo.Pop();
                float most = exact;
                int worst = -1;
                for (int i = a + 1; i < b; i++)
                {
                    float off = Math.Abs(values[a] + (values[b] - values[a]) * (i - a) / (b - a) - values[i]);
                    if (off > most) { most = off; worst = i; }
                }
                if (worst < 0) continue;
                keep[worst] = true;
                todo.Push((a, worst));
                todo.Push((worst, b));
            }
            for (int i = 0; i < keep.Length; i++) if (keep[i]) list.Add(i);
            return list;
        }
    }
}
