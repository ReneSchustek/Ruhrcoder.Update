using BenchmarkDotNet.Running;

// --filter * misst alles, --artifacts <pfad> legt die Ergebnisse dort ab.
_ = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
