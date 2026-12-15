using System.Runtime.InteropServices.JavaScript;

[System.Runtime.Versioning.SupportedOSPlatform("browser")]
public partial class Program
{
    public static void Main() { }

    [JSExport]
    public static int Fare(int distance, int passengers, int tip, float panic, bool vip, bool thrill)
        => FareRules.Calculate(distance, passengers, tip, panic, vip, thrill).Total;

    [JSExport]
    public static float Drive(float speed, float gas, float limit, float acceleration, float approach, bool braking)
        => DriveForces.Longitudinal(speed, gas, limit, acceleration, approach, braking);

    [JSExport]
    public static float Grip(float slip, float grip, float max, float scale)
        => DriveForces.Lateral(slip, grip, max, scale);

    [JSExport]
    public static float Yaw(float input, float speed, float min, float top, float retention,
        float steering, float drift, float boost, bool backwards)
        => DriveForces.Yaw(input, speed, min, top, retention, steering, drift, boost, backwards);
}
