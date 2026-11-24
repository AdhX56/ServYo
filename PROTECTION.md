# Protecting ServYo from reverse-engineering

## The honest truth first
ServYo is a .NET app. .NET programs ship as IL (a high-level bytecode) that the runtime must be
able to read to execute. That means **no .NET app can be made truly impossible to reverse** - the
best anyone can do is raise the cost. "Running in RAM" does **not** change this: every program runs
in RAM, and while it runs the real code is in memory in plaintext where a debugger or a memory
dumper can read it.

So the goal is a **deterrent ladder**, not a guarantee.

## What is already built in
1. **Single-file, self-contained, compressed build** (`SelfContained` + `PublishSingleFile` +
   `EnableCompressionInSingleFile` in the .csproj). The IL is packed inside one compressed exe, so it
   is not a loose `.dll` you can open directly.
2. **No debug symbols** shipped (`DebugType=none`).
3. **Runtime guard** (`Services/Guard.cs`, Release builds only): ServYo quits if it detects an
   attached debugger, a remote debugger, or a CLR profiler - the usual tools for reading code out of
   a live process. This is a deterrent against casual live analysis; a determined person can patch it
   out. It is disabled in Debug builds so you can still debug your own development build.

## For real strength: run the exe through a protector
After `build.bat` produces `dist\ServYo.exe`, feed that exe to a dedicated .NET protector. This is the
only approach that meaningfully stops a determined reverser, because these tools add control-flow
obfuscation, string/resource encryption, anti-dump, anti-debug, and (on the strong ones) native
virtualization of the IL.

**Free / open source**
- **ConfuserEx** (use an actively-maintained fork that supports modern .NET, e.g. ConfuserEx2):
  load `dist\ServYo.exe`, enable the `anti debug`, `anti dump`, `constants` (string encryption),
  `ctrl flow`, `rename`, and `packer (compressor)` protections, then Protect. The *compressor/packer*
  is the piece that encrypts the assembly and loads it from memory at run time - i.e. the
  "run in RAM" behaviour you asked about, done properly.

**Commercial (strongest)**
- **.NET Reactor**, **Eazfuscator.NET**, or **Themida / VMProtect** (with the .NET option). These add
  a native VM that turns your IL into a custom instruction set the standard decompilers cannot read,
  plus hardened anti-dump/anti-debug. This is what commercial software uses.

### Important build note
Protect the **final published exe** (`dist\ServYo.exe`), not the intermediate `bin\` output, and test
the protected exe end-to-end - protectors can occasionally break reflection-based code. ServYo uses
reflection for its WinForms data-binding, so if a protector's aggressive `rename`/`AOT` option breaks
start-up, turn that one option off and keep the rest.

## Why we did not hand-build an encrypted in-memory loader here
It is possible to split ServYo into an encrypted payload + a decrypting launcher by hand, but it is a
large amount of fragile build plumbing for a protection level that a free packer (above) gives you in
a few clicks - and it is still memory-dumpable. The packer route is both stronger and far less work.
