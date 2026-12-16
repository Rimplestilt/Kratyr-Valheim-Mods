using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
    // Capture each page when leaving it, after the reader has searched and scrolled.
    internal sealed class GuideHistory<T>
    {
        private readonly List<T> past=new(), future=new();
        internal bool CanBack => past.Count>0;
        internal bool CanForward => future.Count>0;

        internal void Clear() { past.Clear(); future.Clear(); }
        internal void RemoveWhere(Predicate<T> hidden) { past.RemoveAll(hidden); future.RemoveAll(hidden); }
        internal void Visit(T current)
        {
            if(past.Count==100) past.RemoveAt(0);
            past.Add(current);
            future.Clear();
        }

        internal T Move(T current,bool forward)
        {
            var from=forward?future:past;
            if(from.Count==0) return current;
            (forward?past:future).Add(current);
            var result=from[from.Count-1];
            from.RemoveAt(from.Count-1);
            return result;
        }
    }
}
