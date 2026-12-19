using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ControlLab.UnityPrototype;

internal static class Program
{
    sealed record TestCase(string name, double kp, double ki, double kd, double target = 1,
        string mode = "control", bool reverse = false);
    sealed record Row(int step, double time, double target, double velocity, double position, double force,
        double command, double commanded, double delayed);
    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    static double[] Range(IEnumerable<double> values) => new[] { values.Min(), values.Max() };
    static int Crossings(Row[] rows) => rows.Zip(rows.Skip(1), (a, b) => a.target == b.target
        && (a.velocity-a.target)*(b.velocity-b.target)<0 ? 1 : 0).Sum();
    static int Main(string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            Console.Error.WriteLine("Usage: PidGainCheck <Unity-project-root> [output-directory-relative-to-project-root]");
            return 2;
        }
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string root = Path.GetFullPath(args[0]);
        string output = Path.GetFullPath(Path.Combine(root, args.Length == 2 ? args[1] : "Logs/Verification/pid-motor-gain-audit"));
        Directory.CreateDirectory(output);
        var cases = new List<TestCase>();
        foreach (double kp in new[] {4d,30,50,100,120,200,1000}) cases.Add(new($"p-{kp}",kp,0,0));
        cases.AddRange(new[] {
            new TestCase("default-pid",4,2,.1),
            new TestCase("pi-4-30",4,30,0), new TestCase("pi-4-50",4,50,0),
            new TestCase("pi-30-30",30,30,0), new TestCase("pi-30-50",30,50,0),
            new TestCase("pid-4-2-1",4,2,1), new TestCase("pid-4-2-5",4,2,5),
            new TestCase("pd-30-1",30,0,1), new TestCase("pd-30-5",30,0,5),
            new TestCase("p-30-negative",30,0,0,-1),
            new TestCase("p-30-reverse",30,0,0,1,reverse:true),
            new TestCase("default-pid-reverse",4,2,.1,1,reverse:true),
            new TestCase("constant-6N",0,0,0,1,"six"),
            new TestCase("constant-negative-6N",0,0,0,-1,"negative-six"),
            new TestCase("constant-million-N",0,0,0,1,"million"),
            new TestCase("zero-force",0,0,0,1,"zero"),
            new TestCase("coast-after-2-seconds",0,0,0,1,"coast"),
        });
        var results = new List<object>();
        int totalSamples=0;
        using var csv = new StreamWriter(Path.Combine(output,"source-model-samples.csv"), false, new UTF8Encoding(false));
        csv.WriteLine("case,step,time,target,velocity,position,force,command,commanded,delayed");
        foreach (TestCase test in cases)
        {
            var model = new PidVelocityModel(); model.SetTargetSpeed(test.target); model.Begin();
            double integral=0; double? previous=null;
            var samples=new List<Row>();
            // Kp=1000 grows beyond double precision within a 30 s run.
            int duration=test.kp==1000 ? 400 : 1500;
            for(int i=0;i<duration;++i)
            {
                if(test.reverse && i==750) model.SetTargetSpeed(-test.target);
                double error=model.TargetSpeed-model.V;
                integral+=error*PidVelocityModel.Dt;
                double derivative=previous.HasValue ? -(model.V-previous.Value)/PidVelocityModel.Dt:0;
                previous=model.V;
                double command=test.mode switch {"six"=>6,"negative-six"=>-6,"million"=>1e6,"zero"=>0,"coast"=>i<100?6:0,
                    _=>test.kp*error+test.ki*integral+test.kd*derivative};
                model.Step(command);
                if (!double.IsFinite(model.V) || !double.IsFinite(model.X) || !double.IsFinite(model.AppliedForce)
                    || !double.IsFinite(model.DelayedForce) || model.CommandedForce!=command)
                    throw new InvalidOperationException("Invalid actuator or physical state in " + test.name);
                var row = new Row(model.StepIndex,model.Time,model.TargetSpeed,model.V,model.X,model.AppliedForce,
                    command,model.CommandedForce,model.DelayedForce);
                samples.Add(row);
                csv.WriteLine($"{test.name},{row.step},{row.time:R},{row.target:R},{row.velocity:R},{row.position:R},{row.force:R},{row.command:R},{row.commanded:R},{row.delayed:R}");
            }
            Row[] rows=samples.ToArray(),late=rows.Where(x=>x.time>model.Time-5).ToArray();
            totalSamples+=rows.Length;
            results.Add(new {test.name,test.kp,test.ki,test.kd,test.target,test.mode,test.reverse,
                fixedStepSeconds=PidVelocityModel.Dt,simulatedSeconds=model.Time,
                finalVelocity=model.V,finalPosition=model.X,peakVelocity=rows.Max(x=>x.velocity),minVelocity=rows.Min(x=>x.velocity),
                last5Seconds=new {range=Range(late.Select(x=>x.velocity)),peakToPeak=late.Max(x=>x.velocity)-late.Min(x=>x.velocity),
                    mean=late.Average(x=>x.velocity),targetCrossings=Crossings(late)},
                targetCrossings=Crossings(rows),forceRange=Range(rows.Select(x=>x.force)),
                commandedRange=Range(rows.Select(x=>x.commanded)),delayedRange=Range(rows.Select(x=>x.delayed)),samples=rows.Length});
        }
        var report=new {passed=true,description="Actual C# motor-lag and command-delay plant; controller mirrors packaged default Python. Each complete 20 ms state is exported for independent Python cross-check.",
            utc=DateTime.UtcNow.ToString("O"),cases=results.Count,totalSamples,
            sourceHashes=new Dictionary<string,string>{["Assets/ControlLab/Scripts/PidVelocityModel.cs"]=Hash(Path.Combine(root,"Assets/ControlLab/Scripts/PidVelocityModel.cs")),["Web/PidLesson/public/default_pid.py"]=Hash(Path.Combine(root,"Web/PidLesson/public/default_pid.py"))},
            plant=new {dt=PidVelocityModel.Dt,mass=PidVelocityModel.Mass,drag=PidVelocityModel.Drag,maxForce=(double?)null,
                motorTimeConstant=PidVelocityModel.MotorTimeConstant,controlDelaySteps=PidVelocityModel.ControlDelaySteps,
                controlDelaySeconds=PidVelocityModel.ControlDelaySeconds,
                equations="tau*F'=u_delayed-F; m*v'=F-b*v; x'=v",
                parameterBasis="representative teaching drive response; not identified from a physical cart or TITA"},
            purePTheory=new {steadyStateIfStable="kp / (kp + 0.8) * target",
                note="The old instantaneous-force single-pole stability thresholds do not apply to the motor-lag and delay plant."},results};
        File.WriteAllText(Path.Combine(output,"source-model-result.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n",new UTF8Encoding(false));
        Console.WriteLine(JsonSerializer.Serialize(new {report.passed,report.cases,report.totalSamples,output}));
        return 0;
    }
}
