namespace mRemoteNG.Freeterm.Terminal
{
    public enum StoppedSessionAction
    {
        None,
        Reconnect,
        Close,
    }

    /// <summary>
    /// What a key does in a session whose connection dropped or never opened: R connects again and
    /// Enter closes the tab. Anything else, pasted text included, does nothing.
    /// </summary>
    public static class StoppedSessionKeys
    {
        public static StoppedSessionAction Decide(string typed) => typed switch
        {
            "r" or "R" => StoppedSessionAction.Reconnect,
            "\r" or "\n" => StoppedSessionAction.Close,
            _ => StoppedSessionAction.None,
        };

        public static StoppedSessionAction Decide(System.Windows.Forms.Keys key) => key switch
        {
            System.Windows.Forms.Keys.R => StoppedSessionAction.Reconnect,
            System.Windows.Forms.Keys.Enter => StoppedSessionAction.Close,
            _ => StoppedSessionAction.None,
        };

        /// <summary>
        /// PuTTY keeps its window after the connection ends and renames it "… (inactive)"; that is
        /// how a session that stopped is told from one still running.
        /// </summary>
        public static bool IsInactivePuttyTitle(string windowTitle) =>
            windowTitle != null && windowTitle.TrimEnd().EndsWith("(inactive)", System.StringComparison.OrdinalIgnoreCase);
    }
}
