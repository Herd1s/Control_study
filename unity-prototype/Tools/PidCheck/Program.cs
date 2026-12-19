using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using ControlLab.UnityPrototype;

internal static class Program
{
    static readonly List<object> Checks = new List<object>();
    static readonly List<object> Experiments = new List<object>();
    const double Tolerance = 1e-10;
    static double maxRk4Difference;
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    static void Near(double value, double expected, string name, double tolerance = Tolerance)
    { Require(!double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value - expected) <= tolerance,
        name + ": expected " + expected.ToString("R") + ", actual " + value.ToString("R")); }
    static string State(PidVelocityModel p) => JsonSerializer.Serialize(new {p.X,p.V,p.TargetSpeed,p.StepIndex,
        p.Time,p.CommandedForce,p.DelayedForce,p.AppliedForce,p.IsRunning});
    static PidVelocityModel Running(double target=0) { var p=new PidVelocityModel(); p.SetTargetSpeed(target); p.Begin(); return p; }
    static void Steps(PidVelocityModel p,double force,int count) { for(int i=0;i<count;i++) p.Step(force); }
    static void Check(string name,Action action)
    { try { action(); Checks.Add(new{name,passed=true}); } catch(Exception e) { Checks.Add(new{name,passed=false,error=e.Message}); throw; } }

    sealed class Controller
    {
        readonly double kp,ki,kd; double integral; double? previous;
        public Controller(double p,double i,double d) {kp=p;ki=i;kd=d;}
        public double Control(double target,double actual)
        {
            double error=target-actual;
            integral+=error*.02;
            double derivative=previous.HasValue?-(actual-previous.Value)/.02:0;
            previous=actual;
            return kp*error+ki*integral+kd*derivative;
        }
    }
    static List<double> Control(PidVelocityModel p,Controller c,int steps)
    {
        var speeds=new List<double>();
        for(int i=0;i<steps;i++)
        {
            double old=p.V, oldThrust=p.AppliedForce;
            double request=c.Control(p.TargetSpeed,p.V);
            p.Step(request);
            Require(p.CommandedForce==request && double.IsFinite(p.DelayedForce) && double.IsFinite(p.AppliedForce),
                "unexpected command clipping or non-finite thrust");
            // Over one sample the motor response is monotone between its endpoints.
            double maxForce=Math.Max(Math.Abs(oldThrust),Math.Abs(p.AppliedForce));
            Require(Math.Abs(p.V-old) <= PidVelocityModel.Dt*(maxForce+.8*Math.Abs(old))+Tolerance,
                "velocity jumped rather than integrating force");
            speeds.Add(p.V);
        }
        return speeds;
    }
    static double MaxAbs(List<double> values) {double m=0;foreach(double v in values)m=Math.Max(m,Math.Abs(v));return m;}

    // Independent numerical reference: integrate all three coupled derivatives
    // together at 0.2 ms. Delay is managed by a separate ordinary Queue below.
    struct Reference { public double x,v,f; }
    static Reference Add(Reference y,Reference k,double scale) => new Reference{x=y.x+k.x*scale,v=y.v+k.v*scale,f=y.f+k.f*scale};
    static Reference Derivative(Reference y,double delayed) => new Reference{x=y.v,v=(y.f-.8*y.v),f=(delayed-y.f)/.12};
    static void Rk4(ref Reference y,double delayed,double h)
    {
        var a=Derivative(y,delayed);var b=Derivative(Add(y,a,h/2),delayed);
        var c=Derivative(Add(y,b,h/2),delayed);var d=Derivative(Add(y,c,h),delayed);
        y.x+=h*(a.x+2*b.x+2*c.x+d.x)/6;
        y.v+=h*(a.v+2*b.v+2*c.v+d.v)/6;
        y.f+=h*(a.f+2*b.f+2*c.f+d.f)/6;
    }
    // Continuous closed form from rest under one held command after its delay.
    static Reference ConstantResponse(double input,double t)
    {
        t=Math.Max(0,t-.04);
        double a=.8,b=1/.12,ea=Math.Exp(-a*t),eb=Math.Exp(-b*t);
        double ia=(1-ea)/a,ib=(1-eb)/b;
        return new Reference{f=input*(1-eb),v=input/.8*(1-ea)-input*(ea-eb)/(b-a),
            x=input/.8*(t-ia)-input*(ia-ib)/(b-a)};
    }

    static int Main(string[] args)
    {
        if(args.Length!=2) {Console.Error.WriteLine("Usage: PidCheck <report.json> <PidVelocityModel.cs>");return 2;}
        string error=null;
        try
        {
            Check("fresh model and reset are stationary with zero motor and command states",()=>
            {
                var p=new PidVelocityModel();
                Require(p.X==0&&p.V==0&&p.Time==0&&p.StepIndex==0&&p.TargetSpeed==0&&!p.IsRunning
                    &&p.CommandedForce==0&&p.DelayedForce==0&&p.AppliedForce==0,"nonzero initial state");
            });
            Check("target is reference only and paused commands never enqueue",()=>
            {
                var p=new PidVelocityModel();p.SetTargetSpeed(1);Steps(p,6,50);
                Require(p.V==0&&p.Time==0&&p.CommandedForce==0,"paused input changed state");
                p.Begin();Steps(p,0,10);
                Require(p.X==0&&p.V==0&&p.AppliedForce==0&&p.DelayedForce==0,"paused request leaked into motor queue");
            });
            Check("target clamp changes no physical or lifecycle state",()=>
            {
                var p=Running();p.SetTargetSpeed(double.MaxValue);Near(p.TargetSpeed,1.5,"positive reference");
                p.SetTargetSpeed(-double.MaxValue);Near(p.TargetSpeed,-1.5,"negative reference");
                Require(p.V==0&&p.Time==0&&p.IsRunning,"reference moved plant");
            });
            foreach(double invalid in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                double input=invalid;
                Check("nonfinite target "+input+" is rejected atomically",()=>
                {
                    var p=Running(.7);Steps(p,2,10);string before=State(p);bool rejected=false;
                    try{p.SetTargetSpeed(input);}catch(ArgumentOutOfRangeException){rejected=true;}
                    Require(rejected&&State(p)==before,"invalid target altered state");
                });
                Check("nonfinite force "+input+" leaves physical state and delay queue intact",()=>
                {
                    var p=Running(.7);var reference=Running(.7);p.Step(2);reference.Step(2);
                    foreach(bool paused in new[]{false,true})
                    {
                        if(paused)p.Stop();string before=State(p);bool rejected=false;
                        try{p.Step(input);}catch(ArgumentOutOfRangeException){rejected=true;}
                        Require(rejected&&State(p)==before,"invalid force altered visible state");
                    }
                    p.Begin();
                    for(int i=0;i<12;i++){p.Step(-1);reference.Step(-1);Require(State(p)==State(reference),"invalid force advanced hidden queue");}
                });
            }
            Check("finite peak commands enter the delay queue; an overflowing state never commits",()=>
            {
                var p=Running();
                Steps(p,double.MaxValue,3);
                Require(p.CommandedForce==double.MaxValue && p.DelayedForce==double.MaxValue &&
                    double.IsFinite(p.AppliedForce) && p.AppliedForce>1e300,"peak command clipped");
                for(int i=0;i<200;i++)
                {
                    string before=State(p);
                    try { p.Step(double.MaxValue); }
                    catch(ArithmeticException)
                    {
                        Require(State(p)==before,"overflow changed the last finite sample");
                        return;
                    }
                }
                throw new InvalidOperationException("no overflow reported at sustained peak thrust");
            });
            Check("40 ms transport delay holds the first two intervals exactly at rest",()=>
            {
                var p=Running();p.Step(6);
                Require(p.Time==.02&&p.CommandedForce==6&&p.DelayedForce==0&&p.AppliedForce==0&&p.V==0&&p.X==0,"first interval moved early");
                p.Step(6);
                Require(p.Time==.04&&p.DelayedForce==0&&p.AppliedForce==0&&p.V==0&&p.X==0,"second interval moved early");
                p.Step(6);
                Require(p.Time==.06&&p.DelayedForce==6&&p.AppliedForce>0&&p.AppliedForce<6&&p.V>0&&p.X>0,"first delayed interval missing");
                Near(p.AppliedForce,6*(1-Math.Exp(-.02/.12)),"first motor response");
            });
            Check("FIFO preserves distinct commands with exactly two steps of latency",()=>
            {
                var p=Running();double[] inputs={1,2,-3,4,5,-6,0,0,0};
                for(int i=0;i<inputs.Length;i++)
                {p.Step(inputs[i]);Near(p.CommandedForce,inputs[i],"current request");Near(p.DelayedForce,i<2?0:inputs[i-2],"FIFO output");}
            });
            Check("motor reaches 63.2 percent after one response time following transport delay",()=>
            {
                var p=Running();Steps(p,6,8);
                Near(p.Time,.16,"time");Near(p.AppliedForce,6*(1-Math.Exp(-1)),"one tau force");
                Require(p.AppliedForce<6,"motor jumped directly to command");
            });
            foreach(int direction in new[]{1,-1})
            {
                int sign=direction;
                Check("constant force "+sign+" agrees with complete delayed two-state closed form",()=>
                {
                    var p=Running();
                    for(int i=0;i<500;i++)
                    {
                        p.Step(sign*2);var expected=ConstantResponse(sign*2,p.Time);
                        Near(p.AppliedForce,expected.f,"constant motor force");Near(p.V,expected.v,"constant velocity");Near(p.X,expected.x,"constant position");
                    }
                    Require(Math.Abs(p.V)>1.5&&Math.Abs(p.X)>2.3,"target or track clamped physical motion");
                });
            }
            Check("joint exact integration agrees with fine-step RK4 for varying delayed commands",()=>
            {
                var p=Running(-1.5);var y=new Reference();var queue=new Queue<double>(new[]{0d,0d});
                for(int i=0;i<500;i++)
                {
                    double input=9*Math.Sin(i*.17)-1.1;double delayed=queue.Dequeue();queue.Enqueue(input);
                    p.Step(input);for(int j=0;j<100;j++)Rk4(ref y,delayed,.0002);
                    Near(p.AppliedForce,y.f,"RK4 force");Near(p.V,y.v,"RK4 velocity");Near(p.X,y.x,"RK4 position");
                    maxRk4Difference=Math.Max(maxRk4Difference,Math.Max(Math.Abs(p.AppliedForce-y.f),Math.Max(Math.Abs(p.V-y.v),Math.Abs(p.X-y.x))));
                }
            });
            Check("large finite requests cross the two-step delay unchanged and scale linearly",()=>
            {
                foreach(int sign in new[]{-1,1})
                foreach(double magnitude in new[]{7.5,30,1e6,1e100})
                {
                    var p=Running();
                    double request=sign*magnitude;
                    for(int i=0;i<200;i++)
                    {
                        p.Step(request);
                        Require(p.CommandedForce==request && p.DelayedForce==(i<2 ? 0 : request), "request clipped");
                        var unit=ConstantResponse(sign,p.Time);
                        Near(p.AppliedForce/magnitude,unit.f,"motor response");
                        Near(p.V/magnitude,unit.v,"speed response");
                        Near(p.X/magnitude,unit.x,"position response");
                    }
                }
            });
            Check("command reversal retains delayed old effort and motor thrust cannot flip instantaneously",()=>
            {
                var p=Running();Steps(p,6,100);double oldForce=p.AppliedForce;double oldV=p.V;
                p.Step(-6);
                Require(p.CommandedForce==-6&&p.DelayedForce==6&&p.AppliedForce>0&&p.V>oldV,"reversal bypassed delay");
                p.Step(-6);Near(p.DelayedForce,6,"second delayed reversal interval");
                p.Step(-6);Require(p.DelayedForce==-6&&p.AppliedForce>0&&p.AppliedForce<oldForce,"motor force flipped without response time");
                Steps(p,-6,500);Require(p.V<0&&p.AppliedForce<0,"reversal never reached negative motion");
            });
            Check("zero command retains residual drive then decays to coasting and rest",()=>
            {
                var p=Running();Steps(p,3,50);double before=p.V;p.Step(0);
                Require(p.CommandedForce==0&&p.DelayedForce==3&&p.AppliedForce>0&&p.V>before,"zero request incorrectly erased delayed thrust");
                Steps(p,0,1000);
                Require(p.V>0&&p.V<.000001&&Math.Abs(p.AppliedForce)<1e-50,"zero drive failed to dissipate velocity and motor state");
            });
            Check("pause freezes current thrust and queue and resume matches uninterrupted control",()=>
            {
                var p=Running(1);var q=Running(1);
                for(int i=0;i<17;i++){p.Step(Math.Sin(i));q.Step(Math.Sin(i));}
                p.Stop();string before=State(p);Steps(p,-6,100);Require(State(p)==before,"pause advanced motor or time");
                p.Begin();p.Begin();
                for(int i=0;i<100;i++){p.Step(2*Math.Cos(i));q.Step(2*Math.Cos(i));Require(State(p)==State(q),"pause changed hidden queued commands");}
            });
            Check("reset clears thrust and pending commands but retains target and remains paused",()=>
            {
                var p=Running(-1.2);Steps(p,-4,11);p.Step(6);p.Reset();
                Require(p.TargetSpeed==-1.2&&p.X==0&&p.V==0&&p.Time==0&&p.CommandedForce==0&&p.DelayedForce==0&&p.AppliedForce==0&&!p.IsRunning,"reset omitted motor state");
                string before=State(p);p.Step(6);Require(State(p)==before,"reset silently ran request");p.Begin();Steps(p,0,10);
                Require(p.V==0&&p.X==0&&p.AppliedForce==0&&p.DelayedForce==0,"old queued request reappeared after reset");
            });
            Check("target reversal alone does not alter motor or queue",()=>
            {
                var p=Running(1);var q=Running(1);Steps(p,1,20);Steps(q,1,20);
                p.SetTargetSpeed(-1);
                for(int i=0;i<10;i++){p.Step(1);q.Step(1);Near(p.V,q.V,"target-only velocity");Near(p.X,q.X,"target-only position");Near(p.AppliedForce,q.AppliedForce,"target-only thrust");}
            });
            Check("moderate pure P retains predicted drag equilibrium after motor transients",()=>
            {
                var p=Running(1);var c=new Controller(4,0,0);var values=Control(p,c,1000);
                Near(p.V,4/4.8,"P equilibrium");Near(p.AppliedForce,.8*4/4.8,"P balancing thrust");
                Experiments.Add(new{name="P",kp=4,ki=0,kd=0,actual=p.V,peak=MaxAbs(values),seconds=p.Time});
            });
            Check("default PI converges in both directions with bounded transient overshoot",()=>
            {
                foreach(double target in new[]{-1.5,-.1,.1,1.5})
                {
                    var p=Running(target);var c=new Controller(4,2,0);double peak=MaxAbs(Control(p,c,1250));
                    Near(p.V,target,"PI final speed",.00001);Near(p.AppliedForce,.8*target,"PI drag balancing thrust",.00001);
                    Require(peak<Math.Abs(target)*1.1+.001,"default PI transient exceeded ten percent");
                    Experiments.Add(new{name="PI",target,actual=p.V,peak,seconds=p.Time});
                }
            });
            Check("unchanged default PID remains stable with actual motor and delay",()=>
            {
                foreach(double target in new[]{-1.5,1,1.5})
                {
                    var p=Running(target);var c=new Controller(4,2,.1);double peak=MaxAbs(Control(p,c,1000));
                    Near(p.V,target,"PID speed at twenty seconds",.00002);
                    Require(peak<Math.Abs(target)*1.04+.001,"default PID transient exceeded four percent");
                    Experiments.Add(new{name="PID",target,actual=p.V,peak,seconds=p.Time});
                }
            });
            Check("P30 produces motor-delay oscillation without any added waveform",()=>
            {
                var p=Running(1);var c=new Controller(30,0,0);var speeds=Control(p,c,1500);
                double min=double.PositiveInfinity,max=double.NegativeInfinity;int turns=0;double previousDelta=0;
                for(int i=1250;i<speeds.Count;i++)
                {min=Math.Min(min,speeds[i]);max=Math.Max(max,speeds[i]);double delta=speeds[i]-speeds[i-1];if(delta*previousDelta<0)turns++;previousDelta=delta;}
                Require(min<0&&max>1&&turns>=10&&max-min>10*MaxAbs(speeds.GetRange(0,250)),
                    "expected growing P30 oscillation with motor delay");
                Experiments.Add(new{name="P30",kp=30,ki=0,kd=0,lastFiveMin=min,lastFiveMax=max,turns,peak=MaxAbs(speeds),seconds=p.Time});
            });
            Check("default PID reverses through actual actuator state and settles",()=>
            {
                var p=Running(1.5);var c=new Controller(4,2,.1);Control(p,c,1000);double oldForce=p.AppliedForce;
                p.SetTargetSpeed(-1.5);p.Step(c.Control(p.TargetSpeed,p.V));
                Require(p.CommandedForce < -6&&p.DelayedForce>0&&p.AppliedForce>0&&Math.Abs(p.AppliedForce-oldForce)<.001,"reversal clipped or erased existing effort");
                double peak=MaxAbs(Control(p,c,1249));Near(p.V,-1.5,"reversed steady speed",.00002);
                Require(peak<1.7,"reversal did not remain bounded");
                Experiments.Add(new{name="PID reversal",target=-1.5,actual=p.V,peak,seconds=p.Time});
            });
            Check("zero target stays active and controller brakes through motor dynamics",()=>
            {
                var p=Running(1);var c=new Controller(4,2,.1);Control(p,c,1000);p.SetTargetSpeed(0);
                Require(p.V>.99&&p.IsRunning,"target zero directly reset velocity");Control(p,c,1250);
                Near(p.V,0,"zero target final speed",.00002);Require(p.IsRunning&&p.Time==45,"zero target stopped accepting commands");
            });
            Check("reset replays identical force, queue and motor states deterministically",()=>
            {
                var p=Running(.5);var states=new List<string>();
                for(int i=0;i<250;i++){p.Step(5*Math.Sin(i*.31));states.Add(State(p));}p.Reset();p.Begin();
                for(int i=0;i<250;i++){p.Step(5*Math.Sin(i*.31));Require(State(p)==states[i],"replay diverged after reset");}
            });
        }
        catch(Exception e){error=e.ToString();}
        string reportPath=Path.GetFullPath(args[0]);Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
        var report=new{passed=error==null,utc=DateTime.UtcNow.ToString("O"),runtime=".NET "+Environment.Version,
            modelSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[1]))).ToLowerInvariant(),
            fixedStepSeconds=PidVelocityModel.Dt,massKg=PidVelocityModel.Mass,dragNewtonSecondsPerMetre=PidVelocityModel.Drag,
            maxForceNewtons=(double?)null,motorTimeConstantSeconds=PidVelocityModel.MotorTimeConstant,
            controlDelaySteps=PidVelocityModel.ControlDelaySteps,controlDelaySeconds=PidVelocityModel.ControlDelaySeconds,
            integrator="exact joint ZOH solution of tau*F'=u_delayed-F; m*v'=F-b*v; x'=v",
            independentReference="coupled RK4 at 0.0002 seconds with separately queued delayed inputs",
            maxRk4Difference,tolerance=Tolerance,checks=Checks,experiments=Experiments,error};
        File.WriteAllText(reportPath,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");
        Console.WriteLine(JsonSerializer.Serialize(new{report.passed,checks=Checks.Count,error,report=reportPath}));return error==null?0:1;
    }
}
