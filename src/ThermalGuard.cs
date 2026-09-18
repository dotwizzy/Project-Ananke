// ThermalGuard.cs - the state machine behind the emergency fan reset.
//
// It contains no UI and no hardware calls, so its timing and re-arming rules
// can be tested without a Legion connected.

sealed class ThermalGuard
{
    readonly double limit;
    readonly double hysteresis;
    readonly int customProfile;
    readonly int samplesRequired;
    int hotSamples;
    bool fired;

    public ThermalGuard(double limit, double hysteresis, int customProfile, int samplesRequired)
    {
        this.limit = limit;
        this.hysteresis = hysteresis;
        this.customProfile = customProfile;
        this.samplesRequired = samplesRequired;
    }

    public bool Observe(double temperature, int profile)
    {
        if (profile != customProfile || temperature <= 0)
        {
            hotSamples = 0;
            fired = false;
            return false;
        }

        if (temperature < limit - hysteresis)
        {
            hotSamples = 0;
            fired = false;
            return false;
        }
        if (temperature < limit) return false;

        hotSamples++;
        if (hotSamples < samplesRequired || fired) return false;
        hotSamples = 0;
        fired = true;
        return true;
    }

    // A failed firmware write must be tried again on the next hot sample.
    public void Retry()
    {
        fired = false;
        hotSamples = samplesRequired - 1;
    }
}
