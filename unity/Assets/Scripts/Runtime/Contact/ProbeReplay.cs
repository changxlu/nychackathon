// STUB (T1 step 0): public surface only, bodies are filled in next.
using System;
using System.Collections.Generic;

namespace SurgSim.Contact
{
    public sealed class ProbeReplayResult
    {
        public int Shots;
        public int ShotsWithWitnesses;
        public int Witnesses;
        public int WitnessMismatches;
        public int PatchIdMismatches;
        public int PredAnyMismatches;
        public int Scored;
        public int Tp;
        public int Fp;
        public int Fn;
        public int Tn;
        public int AblationTp;
        public int AblationFp;
        public int AblationFn;
        public int AblationTn;
        public int AblationMismatches;
        public string FirstMismatch;

        public string ToJson() { throw new NotImplementedException(); }
    }

    public static class ProbeReplay
    {
        public const int ExpectedTp = 102;
        public const int ExpectedFp = 0;
        public const int ExpectedFn = 0;
        public const int ExpectedTn = 184;
        public const int ExpectedScored = 286;

        public static ProbeReplayResult Run(GrasperContactReference reference, IEnumerable<string> shotLines, GripTolerance tol) { throw new NotImplementedException(); }
    }
}
