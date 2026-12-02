using System;
using Fulfilment.Simulation;

namespace Fulfilment.AI.Bandit
{
    /// <summary>
    /// Ridge-regression model of one arm (one Utility weight profile) of a linear contextual bandit (Li et al. 2010):
    /// expected reward = θᵀx with θ = A⁻¹b, A = λI + Σ x xᵀ, b = Σ r x. A⁻¹ is kept directly and updated after every
    /// observation with the Sherman–Morrison formula, A⁻¹ ← A⁻¹ − (A⁻¹x)(A⁻¹x)ᵀ / (1 + xᵀA⁻¹x), so no matrix is ever
    /// inverted while the agent runs. xᵀA⁻¹x measures how uncertain the estimate is for this context: it shrinks as
    /// similar contexts are observed.
    /// </summary>
    public sealed class LinearArmModel
    {
        private readonly double[,] aInv;
        private readonly double[] b;
        private readonly double[] theta;
        private readonly double[] scratch;

        public int Dimension { get; }
        public int Observations { get; private set; }

        /// <summary>
        /// Forgetting factor γ (discounted LinUCB, Russac et al. 2019): before every update A ← γA + (1 − γ)λI and b ← γb,
        /// so old observations fade with weight γᵏ and the model follows a changing environment; the ridge term stays λI.
        /// γ = 1 is the ordinary model. The memory is about 1 / (1 − γ) observations.
        /// </summary>
        public double Discount { get; }

        private readonly double lambda;

        public LinearArmModel(int dimension, double lambda = 1.0, double discount = 1.0)
        {
            if (dimension < 1) throw new ArgumentException("dimension must be positive");
            if (lambda <= 0) throw new ArgumentException("lambda must be positive");
            if (discount <= 0 || discount > 1) throw new ArgumentException("discount must be in (0, 1]");
            Dimension = dimension;
            Discount = discount;
            this.lambda = lambda;
            aInv = new double[dimension, dimension];
            for (int i = 0; i < dimension; i++) aInv[i, i] = 1.0 / lambda;
            b = new double[dimension];
            theta = new double[dimension];
            scratch = new double[dimension];
        }

        /// <summary>θ = A⁻¹b, the current coefficient estimate.</summary>
        public double[] Theta => (double[])theta.Clone();

        public double Mean(double[] x)
        {
            Check(x);
            double m = 0;
            for (int i = 0; i < Dimension; i++) m += theta[i] * x[i];
            return m;
        }

        /// <summary>xᵀA⁻¹x: the variance factor of the estimate for context x.</summary>
        public double Variance(double[] x)
        {
            Check(x);
            MultiplyAInv(x, scratch);
            double v = 0;
            for (int i = 0; i < Dimension; i++) v += x[i] * scratch[i];
            return Math.Max(0, v);
        }

        /// <summary>LinUCB score: mean plus alpha times the standard deviation factor.</summary>
        public double UpperConfidence(double[] x, double alpha) => Mean(x) + alpha * Math.Sqrt(Variance(x));

        public void Update(double[] x, double reward)
        {
            Check(x);
            if (Discount < 1.0)
            {
                // A ← γA: the inverse is divided by γ; then the faded part of the ridge term, (1 − γ)λ on every diagonal
                // entry, is added back as one rank-one update per axis.
                for (int i = 0; i < Dimension; i++)
                    for (int j = 0; j < Dimension; j++)
                        aInv[i, j] /= Discount;
                for (int i = 0; i < Dimension; i++) b[i] *= Discount;
                var axis = new double[Dimension];
                double scale = Math.Sqrt((1.0 - Discount) * lambda);
                for (int i = 0; i < Dimension; i++)
                {
                    axis[i] = scale;
                    RankOneUpdate(axis);
                    axis[i] = 0;
                }
            }
            RankOneUpdate(x);
            for (int i = 0; i < Dimension; i++) b[i] += reward * x[i];
            RecomputeTheta();
            Observations++;
        }

        // Sherman–Morrison for A ← A + v vᵀ.
        private void RankOneUpdate(double[] v)
        {
            MultiplyAInv(v, scratch);                       // u = A⁻¹v (A⁻¹ is symmetric)
            double denominator = 1.0;
            for (int i = 0; i < Dimension; i++) denominator += v[i] * scratch[i];
            for (int i = 0; i < Dimension; i++)
                for (int j = 0; j < Dimension; j++)
                    aInv[i, j] -= scratch[i] * scratch[j] / denominator;
        }

        /// <summary>
        /// Linear Thompson Sampling (Agrawal and Goyal 2013): a coefficient vector drawn from N(θ, v²A⁻¹), scored on x.
        /// The draw uses the Cholesky factor of A⁻¹.
        /// </summary>
        public double SampleScore(double[] x, double v, SeededRng rng)
        {
            Check(x);
            double[,] l = Cholesky(aInv, Dimension);
            var z = new double[Dimension];
            for (int i = 0; i < Dimension; i++) z[i] = rng.NextNormal();
            double score = 0;
            for (int i = 0; i < Dimension; i++)
            {
                double sample = theta[i];
                for (int k = 0; k <= i; k++) sample += v * l[i, k] * z[k];
                score += sample * x[i];
            }
            return score;
        }

        /// <summary>A⁻¹ (row by row), then b, then the observation count.</summary>
        public double[] SaveState()
        {
            var state = new double[Dimension * Dimension + Dimension + 1];
            int k = 0;
            for (int i = 0; i < Dimension; i++)
                for (int j = 0; j < Dimension; j++)
                    state[k++] = aInv[i, j];
            for (int i = 0; i < Dimension; i++) state[k++] = b[i];
            state[k] = Observations;
            return state;
        }

        public void LoadState(double[] state, int offset)
        {
            if (state == null || state.Length - offset < StateLength(Dimension))
                throw new ArgumentException($"State needs {StateLength(Dimension)} values from offset {offset}.");
            int k = offset;
            for (int i = 0; i < Dimension; i++)
                for (int j = 0; j < Dimension; j++)
                    aInv[i, j] = state[k++];
            for (int i = 0; i < Dimension; i++) b[i] = state[k++];
            Observations = (int)state[k];
            RecomputeTheta();
        }

        public static int StateLength(int dimension) => dimension * dimension + dimension + 1;

        public double[,] InverseCopy() => (double[,])aInv.Clone();

        private void RecomputeTheta()
        {
            for (int i = 0; i < Dimension; i++)
            {
                double t = 0;
                for (int j = 0; j < Dimension; j++) t += aInv[i, j] * b[j];
                theta[i] = t;
            }
        }

        private void MultiplyAInv(double[] x, double[] result)
        {
            for (int i = 0; i < Dimension; i++)
            {
                double s = 0;
                for (int j = 0; j < Dimension; j++) s += aInv[i, j] * x[j];
                result[i] = s;
            }
        }

        private void Check(double[] x)
        {
            if (x == null || x.Length != Dimension)
                throw new ArgumentException($"Context must have {Dimension} values, got {x?.Length ?? 0}.");
        }

        /// <summary>Lower-triangular L with L Lᵀ = M (M symmetric positive definite); tiny negative pivots are clamped.</summary>
        public static double[,] Cholesky(double[,] m, int n)
        {
            var l = new double[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j <= i; j++)
                {
                    double sum = m[i, j];
                    for (int k = 0; k < j; k++) sum -= l[i, k] * l[j, k];
                    if (i == j) l[i, i] = Math.Sqrt(Math.Max(sum, 1e-12));
                    else l[i, j] = sum / l[j, j];
                }
            return l;
        }
    }
}
