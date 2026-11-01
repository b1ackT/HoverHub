using System.Globalization;

namespace HoverHub.Core;

// Units come from state key names, never from cockpit needle values.
public sealed record WarThunderFlight(double? Ias, double? Tas, double? Altitude, double? Mach,
    double? Load, double? Climb, double? Aoa, double? Fuel, double? FuelCapacity,
    double? Gear, double? Flaps, double? Airbrake)
{
    public static WarThunderFlight Read(WarThunderSnapshot? snapshot)
    {
        double? N(string key)
        {
            if (snapshot is not { StateValid: true, Vehicle.Valid: true } || snapshot.Vehicle.Army != "air"
                || snapshot.StateValues?.TryGetValue(key, out string? raw) != true) return null;
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) ? n : null;
        }
        return new(N("IAS, km/h"), N("TAS, km/h"), N("H, m"), N("M"), N("Ny"), N("Vy, m/s"),
            N("AoA, deg"), N("Mfuel, kg"), N("Mfuel0, kg"), N("gear, %"), N("flaps, %"), N("airbrake, %"));
    }
}
