using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ControlLab.UnityPrototype
{
    /// <summary>
    /// Incremental cross-entropy policy search (CEM), using actual cart-pole
    /// episodes. No controller gains or prerecorded learning curve are loaded.
    /// Candidates are ranked only on training initial states; the disjoint
    /// evaluation set is for reporting and never changes the selected policy.
    /// </summary>
    public sealed class PolicySearchTrainer
    {
        public const int FeatureCount = 7;
        public const int PopulationSize = 32;
        public const int EliteCount = 8;
        public const int TrainingTrials = 4;
        public const int EvaluationTrials = 4;
        public const int DefaultGenerations = 30;
        public const int MaximumAdvanceSteps = 2000;
        public const string AlgorithmName = "CEM · 交叉熵策略搜索";
        static readonly double[] InitialDeviation = { 1, 1, 3, 4, 1, 1, 1 };
        // These lists are separate by construction and are never sampled from
        // the parameter-search RNG, so evaluation does not consume training RNG.
        static readonly double[,] TrainStates = {
            { .04, .0, .0, .0 }, { -.06, .12, -.03, .02 },
            { .08, -.18, .04, -.03 }, { -.035, -.08, -.02, .04 } };
        static readonly double[,] EvaluateStates = {
            { -.05, .0, .02, .01 }, { .065, .2, -.04, .02 },
            { -.075, -.15, .03, -.02 }, { .045, -.22, -.02, -.035 } };

        readonly List<PolicyTrainingPoint> history = new List<PolicyTrainingPoint>();
        readonly ReadOnlyCollection<PolicyTrainingPoint> readOnlyHistory;
        readonly BalanceModel environment = new BalanceModel();
        readonly double[] mean = new double[FeatureCount];
        readonly double[] deviation = new double[FeatureCount];
        readonly double[][] candidates = new double[PopulationSize][];
        readonly double[] candidateReturns = new double[PopulationSize];
        double[] best = new double[FeatureCount];
        double[] evaluated = new double[FeatureCount];
        double[] activeWeights;
        double episodeReturn, groupReturn, groupSeconds;
        int candidateIndex, trialIndex;
        uint randomState;
        bool haveGaussian;
        double spareGaussian;
        enum Stage { InitialTraining, InitialEvaluation, Candidates, Evaluation }
        Stage stage;

        public int Generation { get; private set; }
        public int Episodes { get; private set; }
        public int TotalSteps { get; private set; }
        public int Seed { get; private set; }
        public int MaxGenerations { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsComplete { get; private set; }
        public bool HasEvaluatedPolicy { get; private set; }
        public double BestTrainingReturn { get; private set; }
        public double EvaluationReturn { get; private set; }
        public double EvaluationSeconds { get; private set; }
        public double InitialEvaluationReturn { get; private set; }
        public double InitialEvaluationSeconds { get; private set; }
        public double[] BestWeights => (double[])best.Clone();
        /// <summary>Policy paired with the most recent completed evaluation metrics.</summary>
        public double[] EvaluatedWeights => (double[])evaluated.Clone();
        public int EvaluatedGeneration { get; private set; }
        public RewardWeights FrozenReward { get; private set; }
        public IReadOnlyList<PolicyTrainingPoint> History => readOnlyHistory;
        public BalanceModel CurrentEnvironment => environment;

        public PolicySearchTrainer()
        { readOnlyHistory = history.AsReadOnly(); Reset(RewardWeights.Default); }

        public void Reset(RewardWeights reward, int seed = 42, int maxGenerations = DefaultGenerations)
        {
            if (maxGenerations < 1 || maxGenerations > 200) throw new ArgumentOutOfRangeException(nameof(maxGenerations));
            // Revalidate even a default(struct), which is valid with zero costs.
            reward = new RewardWeights(reward.Angle, reward.Position, reward.Action);
            FrozenReward = reward; Seed = seed; MaxGenerations = maxGenerations;
            randomState = unchecked((uint)seed + 0x9e3779b9u); if (randomState == 0) randomState = 1;
            haveGaussian = false; spareGaussian = 0;
            Array.Clear(mean, 0, FeatureCount); Array.Copy(InitialDeviation, deviation, FeatureCount);
            Array.Clear(candidateReturns, 0, PopulationSize);
            best = new double[FeatureCount]; evaluated = new double[FeatureCount]; activeWeights = best;
            history.Clear(); Generation = EvaluatedGeneration = Episodes = TotalSteps = 0;
            IsRunning = IsComplete = HasEvaluatedPolicy = false;
            BestTrainingReturn = EvaluationReturn = EvaluationSeconds = 0;
            InitialEvaluationReturn = InitialEvaluationSeconds = 0;
            stage = Stage.InitialTraining; candidateIndex = trialIndex = 0;
            groupReturn = groupSeconds = 0; BeginEpisode(false);
        }

        public void Start() { if (!IsComplete) IsRunning = true; }
        public void Pause() { IsRunning = false; }
        public void Resume() { Start(); }
        public void Stop() { Pause(); }

        /// <summary>
        /// Advances at most stepBudget real physics steps, capped at 2000.
        /// Pause/Stop never waits for a generation or starts a background task.
        /// A caller can use a smaller budget to keep a slower display responsive.
        /// </summary>
        public int Advance(int stepBudget = MaximumAdvanceSteps)
        {
            if (stepBudget < 0) throw new ArgumentOutOfRangeException(nameof(stepBudget));
            int used = 0, limit = Math.Min(stepBudget, MaximumAdvanceSteps);
            while (IsRunning && !IsComplete && used < limit)
            {
                environment.Step(ForceUnchecked(activeWeights, environment));
                episodeReturn += environment.Score(FrozenReward).Total;
                ++used; ++TotalSteps;
                // Research rollouts keep the original early stop, unlike the interactive lessons.
                if (environment.Finished || environment.LostBalance) FinishEpisode();
            }
            return used;
        }

        void BeginEpisode(bool evaluation)
        {
            double[,] initial = evaluation ? EvaluateStates : TrainStates;
            environment.Reset(initial[trialIndex, 0], initial[trialIndex, 1], initial[trialIndex, 2], initial[trialIndex, 3]);
            environment.Begin(); episodeReturn = 0;
        }

        void FinishEpisode()
        {
            ++Episodes; ++trialIndex; groupReturn += episodeReturn; groupSeconds += environment.Time;
            bool evaluating = stage == Stage.InitialEvaluation || stage == Stage.Evaluation;
            int trials = evaluating ? EvaluationTrials : TrainingTrials;
            if (trialIndex < trials) { BeginEpisode(evaluating); return; }
            double average = groupReturn / trials, seconds = groupSeconds / trials;
            trialIndex = 0; groupReturn = groupSeconds = 0;
            if (stage == Stage.InitialTraining)
            {
                BestTrainingReturn = average;
                stage = Stage.InitialEvaluation; BeginEpisode(true);
            }
            else if (stage == Stage.InitialEvaluation || stage == Stage.Evaluation)
            {
                EvaluationReturn = average; EvaluationSeconds = seconds; HasEvaluatedPolicy = true;
                evaluated = (double[])activeWeights.Clone(); EvaluatedGeneration = Generation;
                if (stage == Stage.InitialEvaluation)
                { InitialEvaluationReturn = average; InitialEvaluationSeconds = seconds; }
                history.Add(new PolicyTrainingPoint(Generation, BestTrainingReturn, average, seconds, Episodes, TotalSteps));
                if (Generation >= MaxGenerations) { IsComplete = true; IsRunning = false; return; }
                PreparePopulation();
            }
            else
            {
                candidateReturns[candidateIndex] = average;
                // Selection uses only TrainStates scores; no held-out metric is
                // consulted here or in the Gaussian elite update below.
                if (average > BestTrainingReturn)
                { BestTrainingReturn = average; best = (double[])activeWeights.Clone(); }
                ++candidateIndex;
                if (candidateIndex < PopulationSize)
                { activeWeights = candidates[candidateIndex]; BeginEpisode(false); }
                else
                {
                    UpdateDistribution(); ++Generation;
                    stage = Stage.Evaluation; activeWeights = best; BeginEpisode(true);
                }
            }
        }

        void PreparePopulation()
        {
            for (int i = 0; i < PopulationSize; ++i)
            {
                candidates[i] = new double[FeatureCount];
                for (int j = 0; j < FeatureCount; ++j)
                    candidates[i][j] = BalanceModel.Clamp(mean[j] + deviation[j] * Gaussian(), -20, 20);
            }
            // Elitism keeps the empirically best training policy in the pool.
            // It starts at all zeros; no reference-controller weights are used.
            candidates[0] = (double[])best.Clone();
            candidateIndex = 0; stage = Stage.Candidates;
            activeWeights = candidates[0]; BeginEpisode(false);
        }

        void UpdateDistribution()
        {
            int[] order = new int[PopulationSize]; for (int i = 0; i < order.Length; ++i) order[i] = i;
            Array.Sort(order, (left, right) => {
                int compared = candidateReturns[right].CompareTo(candidateReturns[left]);
                return compared != 0 ? compared : left.CompareTo(right);
            });
            for (int j = 0; j < FeatureCount; ++j)
            {
                double average = 0, variance = 0;
                for (int i = 0; i < EliteCount; ++i) average += candidates[order[i]][j];
                average /= EliteCount;
                for (int i = 0; i < EliteCount; ++i)
                { double difference = candidates[order[i]][j] - average; variance += difference * difference; }
                mean[j] = .3 * mean[j] + .7 * average;
                deviation[j] = Math.Max(.06, .3 * deviation[j] + .7 * Math.Sqrt(variance / EliteCount));
            }
        }

        double Uniform()
        {
            uint value = randomState; value ^= value << 13; value ^= value >> 17; value ^= value << 5;
            randomState = value; return (value + .5) / 4294967296.0;
        }
        double Gaussian()
        {
            if (haveGaussian) { haveGaussian = false; return spareGaussian; }
            double radius = Math.Sqrt(-2 * Math.Log(Uniform())), phase = 2 * Math.PI * Uniform();
            spareGaussian = radius * Math.Sin(phase); haveGaussian = true;
            return radius * Math.Cos(phase);
        }

        public static double PolicyForce(double[] weights, BalanceModel model)
        {
            if (weights == null || weights.Length != FeatureCount) throw new ArgumentException("Policy needs seven weights.", nameof(weights));
            if (model == null) throw new ArgumentNullException(nameof(model));
            foreach (double weight in weights)
            {
                BalanceModel.Finite(weight, nameof(weights));
                if (Math.Abs(weight) > 20) throw new ArgumentOutOfRangeException(nameof(weights), "Policy weights must stay within the search bounds [-20,20].");
            }
            return ForceUnchecked(weights, model);
        }

        static double ForceUnchecked(double[] weights, BalanceModel model)
        {
            double sum = weights[0] * model.X / BalanceModel.PositionLimit + weights[1] * model.V / 2
                + weights[2] * model.Theta / .2 + weights[3] * model.Omega / 2
                + weights[4] * model.AppliedForce / BalanceModel.MaxForce
                + weights[5] * model.PendingForce0 / BalanceModel.MaxForce
                + weights[6] * model.PendingForce1 / BalanceModel.MaxForce;
            return BalanceModel.MaxForce * Math.Tanh(sum);
        }
    }

    public sealed class PolicyTrainingPoint
    {
        public int Generation { get; }
        public double TrainingReturn { get; }
        public double EvaluationReturn { get; }
        public double EvaluationSeconds { get; }
        public int Episodes { get; }
        public int Steps { get; }
        public PolicyTrainingPoint(int generation, double trainingReturn, double evaluationReturn,
            double evaluationSeconds, int episodes, int steps)
        { Generation = generation; TrainingReturn = trainingReturn; EvaluationReturn = evaluationReturn;
          EvaluationSeconds = evaluationSeconds; Episodes = episodes; Steps = steps; }
    }
}
