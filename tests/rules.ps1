$ErrorActionPreference='Stop'
# Compile the same dependency-free rules as the plugin, with tests in the same assembly.
$rules=Get-Content (Join-Path $PSScriptRoot '..\src\DrivingRules.cs') -Raw
$tests=@'
namespace NsgpWheel {
public static class Regression {
    static int checks;
    static void Equal(float actual,float expected,string name) {
        if(float.IsNaN(actual) || System.Math.Abs(actual-expected)>0.0001f)
            throw new System.Exception(name+" expected "+expected+", got "+actual);
        checks++;
    }
    public static int Run() {
        Equal(DrivingRules.Pedal(0,0,32000,0),0,"released");
        Equal(DrivingRules.Pedal(-32704,-32767,14567,0),0,"released MOZA brake with noise");
        Equal(DrivingRules.Pedal(-32710,-32767,32767,0),0,"released MOZA accelerator with noise");
        Equal(DrivingRules.Pedal(16000,0,32000,0),0.5f,"half pedal");
        Equal(DrivingRules.Pedal(0,32000,-32000,0),0.5f,"inverted");
        Equal(DrivingRules.Pedal(99,0,10000,0.02f),0,"dead zone");
        Equal(DrivingRules.Pedal(-24000,0,32000,0),0,"combined gas during brake");
        Equal(DrivingRules.Pedal(24000,0,-32000,0),0,"combined brake during gas");
        int gear=1;
        for(int tick=0;tick<500;tick++)
            Equal(DrivingRules.Propulsion(gear,0,1),0,"ten-second brake hold");
        Equal(DrivingRules.Propulsion(gear,1,0.25f),0,"brake priority");
        Equal(DrivingRules.SelectDirection(gear,-1,3,0),1,"moving direction request");
        Equal(DrivingRules.SelectDirection(gear,-1,0,0.1f),1,"pressed accelerator");
        gear=DrivingRules.SelectDirection(gear,0,0,0);
        Equal(DrivingRules.Propulsion(gear,1,0),0,"neutral");
        gear=DrivingRules.SelectDirection(gear,-1,0,0);
        Equal(DrivingRules.Propulsion(gear,0,0),0,"reverse idle");
        Equal(DrivingRules.Propulsion(gear,0.6f,0),-0.6f,"reverse gas");
        Equal(DrivingRules.Propulsion(gear,0.6f,0.25f),0,"reverse braking");
        Equal(DrivingRules.SelectDirection(gear,1,-3,0),-1,"rolling backwards");
        Equal(DrivingRules.SelectDirection(gear,1,0,0),1,"return to drive");
        float peak=DrivingRules.FrontTorque(1,0.18f,1,1);
        Equal(DrivingRules.FrontTorque(1,0.18f,0,1),0,"front tires airborne");
        Equal(DrivingRules.FrontTorque(1,-0.18f,1,1),-peak,"steering symmetry");
        Equal(DrivingRules.FrontTorque(1,0.18f,1,0.5f),peak*0.5f,"wet grip");
        if(DrivingRules.FrontTorque(2,0.35f,1,1)>peak*0.4f || DrivingRules.FrontTorque(1,0.18f,2,1)<=peak)
            throw new System.Exception("Load must build torque and sustained understeer must release it");
        Equal(DrivingRules.RearCorrection(0.5f,0.4f,0.2f),0,"stable rear axle");
        Equal(DrivingRules.RearCorrection(2,0.5f,0.2f),-DrivingRules.RearCorrection(2,0.5f,-0.2f),"countersteer symmetry");
        if(DrivingRules.RearCorrection(2,0.5f,0.2f)>=0) throw new System.Exception("countersteer polarity");
        Equal(DrivingRules.RollingAlignment(0),0,"no parking spring");
        Equal(DrivingRules.RollingAlignment(0.1f),0,"stationary jitter");
        if(!(DrivingRules.RollingAlignment(2)<DrivingRules.RollingAlignment(15) && DrivingRules.RollingAlignment(15)<DrivingRules.RollingAlignment(45)))
            throw new System.Exception("Alignment must build with speed");
        Equal(DrivingRules.BumpKick(0.5f,0.6f),0,"subthreshold tire load");
        Equal(DrivingRules.BumpKick(1.35f,0.6f),0.5f,"tire load spike");
        Equal(DrivingRules.BumpKick(-2,0.6f),0,"unloading");
        Equal(DrivingRules.CollisionKick(20,0),1,"centered head-on impact");
        Equal(DrivingRules.CollisionKick(20,-0.1f),-1,"opposite side impact");
        Equal(DrivingRules.CollisionKick(0.5f,1),0,"resting body contact");
        float center=DrivingRules.CenterTorque(0.01f,1,0,0);
        Equal(DrivingRules.CenterTorque(0,1,0,0),0,"neutral center");
        Equal(DrivingRules.CenterTorque(-0.01f,1,0,0),-center,"center symmetry");
        Equal(DrivingRules.CenterTorque(0.01f,0,0,0),0,"airborne center");
        // The on-centre spring fades gradually past its peak (it no longer cuts off; lock resistance takes over).
        float centerPeak=DrivingRules.CenterTorque(0.2f,1,0,0), wide=DrivingRules.CenterTorque(0.5f,1,0,0);
        if(!(wide>0 && wide<0.5f*centerPeak)) throw new System.Exception("large steering angle should fade below half the peak, got "+wide+" vs "+centerPeak);
        checks++;
        Equal(DrivingRules.RollingAlignment(0)*center,0,"no stationary centering");
        if(!(center>0 && DrivingRules.CenterTorque(0.02f,1,0,0)>center &&
             DrivingRules.CenterTorque(0.01f,1,2,0)<center && DrivingRules.CenterTorque(0.01f,1,0,2)<center))
            throw new System.Exception("On-center buildup and release at the grip limit");
        return checks+4;
    }
}}
'@
Add-Type -TypeDefinition ($rules + [Environment]::NewLine + $tests)
Write-Output ("Passed {0} driving-rule assertions" -f [NsgpWheel.Regression]::Run())

