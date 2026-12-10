using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using mRemoteNG.UI.Tabs;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.UI.Freeterm
{
    public enum SplitMode { Single, SideBySide, Stacked, Four }

    /// <summary>Arranges the open terminals of a connection panel in one, two or four areas.</summary>
    [SupportedOSPlatform("windows")]
    public static class TerminalSplit
    {
        public static int Areas(SplitMode mode) => mode switch { SplitMode.Single => 1, SplitMode.Four => 4, _ => 2 };

        /// <summary>Which area each of <paramref name="terminals"/> tabs goes to: the first ones open the areas, the rest take turns.</summary>
        public static int[] Distribute(int terminals, SplitMode mode)
        {
            int areas = Math.Max(1, Math.Min(Areas(mode), terminals));
            return Enumerable.Range(0, Math.Max(0, terminals)).Select(i => i % areas).ToArray();
        }

        public static void Apply(DockPanel dock, SplitMode mode)
        {
            if (dock == null) return;
            List<DockContent> documents = dock.DocumentsToArray().OfType<DockContent>().Where(d => !d.IsHidden && d.Pane != null).ToList();
            if (documents.Count == 0) return;
            List<DockContent> terminals = documents.Where(d => d is ConnectionTab).ToList();
            DockContent anchor = terminals.FirstOrDefault() ?? documents[0];

            // Everything back into one area first; tabs that are not terminals stay there.
            foreach (DockContent document in documents)
                if (!ReferenceEquals(document, anchor) && !ReferenceEquals(document.Pane, anchor.Pane)) document.Show(anchor.Pane, null);

            int[] plan = Distribute(terminals.Count, mode);
            int areas = plan.Length == 0 ? 0 : plan.Max() + 1;
            if (areas >= 2)
            {
                DockPane[] panes = new DockPane[areas];
                panes[0] = anchor.Pane;
                terminals[1].Show(panes[0], mode == SplitMode.Stacked ? DockAlignment.Bottom : DockAlignment.Right, 0.5);
                panes[1] = terminals[1].Pane;
                if (areas > 2) { terminals[2].Show(panes[0], DockAlignment.Bottom, 0.5); panes[2] = terminals[2].Pane; }
                if (areas > 3) { terminals[3].Show(panes[1], DockAlignment.Bottom, 0.5); panes[3] = terminals[3].Pane; }
                for (int i = areas; i < terminals.Count; i++) terminals[i].Show(panes[plan[i]], null);
            }

            anchor.Activate();
        }
    }
}
