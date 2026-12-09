using System.Globalization;

namespace HoverHub.Core;

// Units come from state key names, never from cockpit needle values.
public sealed record WarThunderFlight(double? Ias, double? Tas, double? Altitude, double? Mach,
    double? Load, double? Climb, double? Aoa, double? Fuel, double? FuelCapacity,
    double? Gear, double? Flaps, double? Airbrake)
{
    // Cockpit instruments and state are independent endpoints. Missing instruments do
    // not invalidate explicit flight-state units; they also do not identify a model.
    public static bool Available(WarThunderSnapshot? s) => s is {StateValid:true}
        && s.Time-(s.StateTime??s.Time)<=TimeSpan.FromMilliseconds(1500)
        && !(s.Vehicle.Valid && s.Vehicle.Army.Length>0 && s.Vehicle.Army!="air")
        && (s.Vehicle is {Valid:true,Army:"air"} || s.StateValues?.ContainsKey("IAS, km/h")==true || s.StateValues?.ContainsKey("TAS, km/h")==true);
    public static WarThunderFlight Read(WarThunderSnapshot? snapshot)
    {
        double? N(string key)
        {
            if (!Available(snapshot) || snapshot?.StateValues?.TryGetValue(key, out string? raw) != true) return null;
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) ? n : null;
        }
        return new(N("IAS, km/h"), N("TAS, km/h"), N("H, m"), N("M"), N("Ny"), N("Vy, m/s"),
            N("AoA, deg"), N("Mfuel, kg"), N("Mfuel0, kg"), N("gear, %"), N("flaps, %"), N("airbrake, %"));
    }
}
