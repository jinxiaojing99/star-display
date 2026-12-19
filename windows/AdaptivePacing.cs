// Adaptive capture cadence: active scenes target 30 fps, idle scenes progressively back off.
internal sealed class AdaptivePacing {
    private int idle;
    public int NextDelay(bool sent, double workMs) {
        if (sent) idle=0;
        else if (idle<1000) idle++;
        int target=idle<3 ? 33 : idle<10 ? 67 : idle<30 ? 125 : 250;
        int delay=(int)(target-workMs);
        return delay>0 ? delay : 0;
    }
}
