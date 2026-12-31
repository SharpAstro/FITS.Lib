# ReleasedSpeed

Times the library's work in a **published** program: planes read by `FitsReader`, arrays read by `Fits`, tile-compressed images decoded whole, planes
written by `FitsWriter`. The programs that use this library are published ahead of time (tianwen's are), and there a loop may cost something
else than in a build.

A build (`dotnet run`, the tests, the benchmark beside them) is compiled for the processor at hand while it runs. A published x64 program is compiled before,
for whatever processor it asks for, and calls a function where that one has no instruction. Up to December 2026 the byte swap was such a
call, for every sixteen bytes, and nothing showed it.

```bash
# the files it reads: one star field in every sample type, plain and compressed (needs astropy)
python tools/ReleasedSpeed/make-files.py C:/temp/fits-speed/files

# for any x64 processor, as a program is made that says nothing, and for SSE4.2, as tianwen's are
dotnet publish tools/ReleasedSpeed/ReleasedSpeed.csproj -c Release -r win-x64 -o C:/temp/fits-speed/any
dotnet publish tools/ReleasedSpeed/ReleasedSpeed.csproj -c Release -r win-x64 -o C:/temp/fits-speed/sse42 -p:IlcInstructionSet=x86-64-v2

# in turns, part by part
python tools/ReleasedSpeed/compare.py C:/temp/fits-speed/files any=C:/temp/fits-speed/any/ReleasedSpeed.exe sse42=C:/temp/fits-speed/sse42/ReleasedSpeed.exe
```

- **Always compare in turns**, which `compare.py` does, and keep the quickest run of each: whatever else the machine does then falls on all of them alike. Compare a
  program with itself once to see how far to trust a table. A part of less than a millisecond is easily 10 to 20% off.
- **The last column of the program's own output stands for the result.** Programs that read the same pixels print the same number, and `compare.py` says "another result"
  where they don't. Every loop here is to give the same bits as before.
- **An x64 program on an Arm64 computer is translated while it runs.** It shows whether something is a call (several times as long), not what it costs. Take
  milliseconds from an x64 computer.
- `--only "compressed rice"` runs the parts whose name holds those words, `--list` names all of them.
- A publish that ends with "'vswhere.exe' is not recognized" wants `C:/Program Files (x86)/Microsoft Visual Studio/Installer` on the `PATH`: the setup script of
  Visual Studio 18 calls it by its bare name, and its complaint ends up in front of the linker's path.
