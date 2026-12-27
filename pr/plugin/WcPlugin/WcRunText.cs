namespace WorldsCollide.PR
{
    // The tracker overlay's own line under the time (the kit's TrackerServer.OverlayPage), without the game: Wc.Tests reads it too.
    static class WcRunText
    {
        internal const string OverlayTitle = "WC tracker";
        internal const string OverlayCounts =
            "'Checks '+((j.checks||{}).done||0)+'/'+((j.checks||{}).total||0)+' &middot; Characters '+((j.characters||{}).found||0)+'/14 &middot; Espers '+((j.espers||{}).found||0)+" +
            "'<br>Bosses '+((j.bosses||{}).defeated||0)+'/'+((j.bosses||{}).total||0)+' &middot; Dragons '+((j.dragons||{}).defeated||0)+'/8'";
    }
}
