// Checks the fade and dictation rules against a fake volume. It never touches real audio.
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name}"); if (!ok) Environment.ExitCode = 1; }
TimeSpan S(double s) => TimeSpan.FromSeconds(s);
bool Near(float a, double b) => Math.Abs(a - b) < 0.01;

// Fade rules.
var f = new Fake { Level = 0.75f }; var v = new SessionVolume(f);
var clock = System.Diagnostics.Stopwatch.StartNew();
Check("lower is gradual and reaches 20%", v.Lower() && f.Level == 0.2f && f.Sets.Count > 4 && f.Sets.Zip(f.Sets.Skip(1)).All(p => p.Second <= p.First));
Check("lower takes about 400 ms", clock.ElapsedMilliseconds is >= 390 and < 600);
f.Sets.Clear();
Check("restore is exact and never overshoots", v.Restore() && f.Level == 0.75f && f.Sets.Max() <= 0.75f);
f = new Fake { Level = 1f, ChangeAfter = 3 }; v = new SessionVolume(f);
Check("manual change during a fade stops it", !v.Lower() && f.Level == 0.9f);

// Dictation rules.
int opens = 0; Fake? player = null; string reason = "nothing is playing"; var log = new List<string>();
bool paused = false, blind = false; var app = "app"; PendingVolumes? pending = null; Fake? opened = null; var states = new List<(DuckingState State, float Level)>();
// Lowers in a single update unless a test asks for a fade down.
DictationSettings settings = new();
DictationDucker New(double delay = 1, double fade = 3, double down = 0, int floor = 20) { settings = new() { Floor = floor, FadeDown = (decimal)down, Wait = (decimal)delay, FadeUp = (decimal)fade }; opens = 0; paused = false; log.Clear(); states.Clear(); return new(() => { if (blind) throw new System.Runtime.InteropServices.COMException(); opens++; opened = player; return player is null || paused ? (null, reason) : (new(app, player, app), ""); }, id => blind ? throw new System.Runtime.InteropServices.COMException() : !paused && player == opened ? PlayerState.Playing : !paused ? PlayerState.Replaced : PlayerState.Paused, () => settings, log.Add, value => states.Add((value, opened!.Level)), pending); }
// Feed dictation or silence every 20 ms, like the real loop, up to the given time.
void Talk(DictationDucker d, double from, double to) { for (var t = from; t <= to + 0.0001; t += 0.02) d.Update(true, S(t)); }
void Quiet(DictationDucker d, double from, double to) { for (var t = from; t <= to + 0.0001; t += 0.02) d.Update(false, S(t)); }

player = new Fake { Level = 1f }; var d = New();
d.Update(false, S(0)); Check("idle changes nothing", opens == 0 && player.Level == 1f);
d.Update(true, S(1)); d.Update(true, S(2)); Check("dictation lowers once", player.Level == 0.2f && opens == 1);
player.Sets.Clear();
Quiet(d, 10, 10.98); Check("nothing changes during the delay", player.Level == 0.2f && player.Sets.Count == 0);
Quiet(d, 11, 12); Check("one third of the fade", Near(player.Level, 0.2 + 0.8 / 3));
Quiet(d, 12.02, 13); Check("two thirds of the fade", Near(player.Level, 0.2 + 1.6 / 3));
Quiet(d, 13.02, 14.02); Check("back to the original at 4 s", player.Level == 1f);
Check("rise has no audible jumps", player.Sets.Zip(player.Sets.Skip(1)).All(p => p.Second >= p.First && p.Second - p.First < 0.01));

d = New(); d.Update(true, S(0)); Quiet(d, 1, 3.5); var middle = player.Level; d.Update(true, S(3.6));
Check("resuming mid-rise lowers again", middle > 0.5f && player.Level == 0.2f && opens == 1);
Quiet(d, 5, 9.1); Check("and still returns to the first original", player.Level == 1f);
d = New(); d.Update(true, S(0)); Quiet(d, 1, 1.5); d.Update(true, S(1.6)); Quiet(d, 2, 2.9);
Check("resuming during the delay restarts it", player.Level == 0.2f); Quiet(d, 2.92, 6.1);

d = New(5, 3); d.Update(true, S(0)); Quiet(d, 1, 5.9); var held = player.Level; Quiet(d, 5.92, 9.1);
Check("5 s delay plus 3 s fade", held == 0.2f && player.Level == 1f);
d = New(0, 1); d.Update(true, S(0)); Quiet(d, 1, 1.5); middle = player.Level; Quiet(d, 1.52, 2.1);
Check("no delay plus 1 s fade", Near(middle, 0.6) && player.Level == 1f);

player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); player.Level = 0.5f; d.Update(true, S(1)); Quiet(d, 2, 2.9);
Check("manual change kept through the delay", player.Level == 0.5f);
Quiet(d, 2.92, 4.5); Check("rise starts from the manual value", Near(player.Level, 0.75));
Quiet(d, 4.52, 6.1); Check("then returns to the original", player.Level == 1f);

player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); Quiet(d, 1, 3); player.Level = 0.3f; Quiet(d, 3.02, 8);
Check("manual change during the rise is final", player.Level == 0.3f);

player = new Fake { Level = 0.09f }; d = New(); d.Update(true, S(0)); player.Level = 0.8f; d.Update(true, S(1)); Quiet(d, 2, 9);
Check("quiet player is never touched", player.Sets.Count == 0 && player.Level == 0.8f);

player = null; d = New(); d.Update(true, S(0)); d.Update(true, S(1));
Check("skip reason is logged once", log.Count(l => l.Contains(reason)) == 1);
player = new Fake { Level = 1f }; d.Update(true, S(2)); Check("music started mid-dictation is lowered", player.Level == 0.2f);
player.Sets.Clear(); d.Finish(atOnce: true); d.Finish(atOnce: true); Check("exit restores in one step and twice is safe", player.Level == 1f && player.Sets.Count == 1);

player = new Fake { Level = 1f, Throw = true }; d = New(down: 0.4); bool threw = false;
try { Talk(d, 0, 0.5); } catch (System.Runtime.InteropServices.COMException) { threw = true; }
player.Throw = false; Quiet(d, 1, 5.1);
Check("error while lowering still restores", threw && player.Level == 1f);

// Fade down, one step per update.
player = new Fake { Level = 1f }; d = New(down: 4); Talk(d, 0, 2); Check("a 4 s fade down is halfway at 2 s", Near(player.Level, 0.6) && d.IsLowering);
Talk(d, 2.02, 4.02); Check("and reaches the floor at 4 s without audible jumps", player.Level == 0.2f && !d.IsLowering && player.Sets.Zip(player.Sets.Skip(1)).All(p => p.Second <= p.First && p.First - p.Second < 0.01));
player.Sets.Clear(); Talk(d, 4.04, 6); Check("then it stays there", player.Sets.Count == 0); d.Finish(atOnce: true);
d = New(down: 10); Talk(d, 0, 5); held = player.Level; Quiet(d, 5.02, 5.9); Check("ending early keeps the level during the wait", Near(held, 0.6) && player.Level == held && !d.IsLowering);
Quiet(d, 5.92, 9.1); Check("and rises from there to the original", player.Level == 1f);
d = New(down: 2); Talk(d, 0, 1); Quiet(d, 1.02, 1.5); Talk(d, 1.52, 3.6); Check("resuming after an early end finishes the fade down", player.Level == 0.2f); d.Finish(atOnce: true);
d = New(down: 10); Talk(d, 0, 5); player.Sets.Clear(); d.Finish(atOnce: true); Check("exit during a long fade down restores in one step", player.Level == 1f && player.Sets.Count == 1);
d = New(down: 2); Talk(d, 0, 1); player.Level = 0.9f; Talk(d, 1.02, 4); Check("a manual change stops the fade down and is kept", player.Level == 0.9f); Quiet(d, 4.02, 8.1); Check("and the original returns", player.Level == 1f);
d = New(down: 4); Talk(d, 0, 1); paused = true; Talk(d, 1.02, 2.1); Check("a pause during the fade down restores", player.Level == 1f && !d.IsLowering); paused = false; d.Finish(atOnce: true);

// Floor and times from the settings.
player = new Fake { Level = 0.8f }; d = New(floor: 90); Talk(d, 0, 1); Quiet(d, 1.02, 6); Check("80% with a 90% floor is never touched", player.Sets.Count == 0 && player.Level == 0.8f && states.Count == 0);
player = new Fake { Level = 1f }; d = New(floor: 90); Talk(d, 0, 1); Check("100% drops to a 90% floor", player.Level == 0.9f); Quiet(d, 1.02, 5.1); Check("and returns", player.Level == 1f);
var loudOne = player = new Fake { Level = 1f }; d = New(floor: 90); Talk(d, 0, 1); var quietOne = player = new Fake { Level = 0.8f }; Talk(d, 1.02, 2);
Check("switching from 100% to 80% with a 90% floor restores one and leaves the other", loudOne.Level == 1f && quietOne.Sets.Count == 0);
player = loudOne; Talk(d, 2.02, 3); Check("and switching back lowers the first again", loudOne.Level == 0.9f && quietOne.Level == 0.8f); Quiet(d, 3.02, 7.1); Check("which returns to 100%", loudOne.Level == 1f && quietOne.Level == 0.8f);
player = new Fake { Level = 1f }; d = New(floor: 90); Talk(d, 0, 1); player.Level = 0.3f; Quiet(d, 1.02, 2.2); middle = player.Level; Talk(d, 2.22, 3); Check("resuming below a 90% floor does not jump up to it", middle < 0.5f && Near(player.Level, middle)); d.Finish(atOnce: true);
player = new Fake { Level = 0.5f }; d = New(floor: 0); Talk(d, 0, 1); Check("a 0% floor silences", player.Level == 0f); d.Finish(atOnce: true); Check("and restores", player.Level == 0.5f);
player = new Fake { Level = 1f }; d = New(floor: 100); Talk(d, 0, 1); Check("a 100% floor changes nothing", player.Sets.Count == 0); d.Finish(atOnce: true);
d = New(); Talk(d, 0, 1); settings = settings with { Wait = 0, FadeUp = 1 }; Quiet(d, 1.02, 2.1); Check("times changed while dictating apply when it ends", player.Level == 1f);
settings = settings with { Floor = 50 }; Talk(d, 3, 4); Check("and a new floor applies to the next dictation", player.Level == 0.5f); d.Finish(atOnce: true);

// Pause during dictation.
player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); player.Sets.Clear();
paused = true; d.Update(true, S(1)); d.Update(true, S(1.5)); paused = false; d.Update(true, S(1.75)); paused = true; d.Update(true, S(2)); d.Update(true, S(2.9));
Check("brief pauses between tracks are ignored", player.Level == 0.2f && player.Sets.Count == 0 && opens == 1);
player.Sets.Clear(); d.Update(true, S(3)); Check("pause restores in one step while dictation continues", player.Level == 1f && player.Sets.Count == 1 && d.IsWaitingForPlayer);
player.Sets.Clear(); d.Update(true, S(4)); Check("paused player is left alone", player.Level == 1f && player.Sets.Count == 0);
paused = false; d.Update(true, S(5)); Check("resuming lowers in one step", player.Level == 0.2f && player.Sets.Count == 1);
Quiet(d, 6, 10.1); Check("and the end of dictation restores", player.Level == 1f && !d.IsWaitingForPlayer);

player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); paused = true; d.Update(true, S(1)); d.Update(true, S(2)); Quiet(d, 3, 4); player.Sets.Clear(); paused = false; Quiet(d, 4.02, 7.1);
Check("resuming after dictation ends changes nothing", player.Level == 1f && player.Sets.Count == 0);
player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); paused = true; d.Update(true, S(1)); Quiet(d, 1.2, 5.3);
Check("pausing as dictation ends still restores", player.Level == 1f);
var spotify = player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); paused = true; d.Update(true, S(1)); d.Update(true, S(2));
var youtube = player = new Fake { Level = 0.6f }; paused = false; d.Update(true, S(3)); var both = (spotify.Level, youtube.Level); Quiet(d, 4, 8.1);
Check("switching players handles each one", both == (1f, 0.2f) && spotify.Level == 1f && youtube.Level == 0.6f);

spotify = player = new Fake { Level = 0.9f }; d = New(); d.Update(true, S(0)); paused = true; d.Update(true, S(1));
Check("polls fast while a pause is unconfirmed", d.IsWaitingForPlayer && spotify.Level == 0.2f);
youtube = player = new Fake { Level = 0.6f }; paused = false; d.Update(true, S(1.05));
Check("a quick swap restores one and lowers the other in the same step", spotify.Level == 0.9f && youtube.Level == 0.2f && youtube.Sets.Count == 1);
Quiet(d, 2, 6.1); Check("and the new one returns to its own original", youtube.Level == 0.6f && spotify.Level == 0.9f);

// States for the tray icon, reported as each one begins.
const DuckingState idle = DuckingState.Idle, low = DuckingState.Lowered, raising = DuckingState.Raising;
bool States(params DuckingState[] expected) => states.Select(s => s.State).SequenceEqual(expected);
player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); Check("low is reported before the drop", States(low) && states[0].Level == 1f && player.Level == 0.2f);
d.Update(false, S(1)); Check("raising is reported as soon as dictation ends, before the volume moves", States(low, raising) && states[1].Level == 0.2f);
Quiet(d, 1.02, 3); Check("and only once, through the delay and the rise", States(low, raising) && player.Level > 0.4f);
d.Update(true, S(3.1)); Check("resuming goes straight back to low", States(low, raising, low) && player.Level == 0.2f);
Quiet(d, 4, 8.1); Check("idle comes when the volume is back", States(low, raising, low, raising, idle) && states[^1].Level == 1f);
d = New(); d.Update(true, S(0)); Quiet(d, 1, 1.5); d.Update(true, S(1.6)); Check("resuming during the delay does too", States(low, raising, low)); d.Finish(atOnce: true);
d = New(); d.Update(true, S(0)); paused = true; d.Update(true, S(1)); d.Update(true, S(2)); paused = false; d.Update(true, S(3));
Check("a pause goes idle and resuming goes straight to low", States(low, idle, low)); d.Finish(atOnce: true);
d = New(); d.Update(true, S(0)); Quiet(d, 1, 3); player.Level = 0.3f; Quiet(d, 3.02, 3.1); Check("a manual change during the rise goes idle", States(low, raising, idle));
player = new Fake { Level = 0.1f }; d = New(); d.Update(true, S(0)); Quiet(d, 1, 6); Check("a quiet player reports nothing", States());
player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); Quiet(d, 1, 3.5); middle = player.Level; player.Sets.Clear(); d.Finish(atOnce: true);
Check("exit in the middle of the rise restores in one step", middle < 1f && player.Level == 1f && player.Sets.Count == 1 && States(low, raising, idle));
player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); double ended = 0, loud = 0; for (var t = 1.0; ended == 0 && t < 9; t += 0.02) { d.Update(false, S(t)); if (loud == 0 && player.Level > 0.7f) loud = t - 1; if (states[^1].State == idle) ended = t - 1; }
Check($"the up arrow lasts the wait plus the rise ({ended:0.0} s, 70% volume at {loud:0.0} s)", Math.Abs(ended - 4) < 0.05);

// A player at or below the floor is never raised to it, also after switching players.
spotify = player = new Fake { Level = 0.9f }; d = New(); d.Update(true, S(0)); youtube = player = new Fake { Level = 0.1f }; d.Update(true, S(1));
Check("switching to a quiet player restores the first and leaves it alone", spotify.Level == 0.9f && youtube.Level == 0.1f && youtube.Sets.Count == 0);
player = spotify; d.Update(true, S(2)); Check("and switching back uses its own original", spotify.Level == 0.2f && youtube.Sets.Count == 0);
Quiet(d, 3, 7.1); Check("which returns at the end", spotify.Level == 0.9f && youtube.Level == 0.1f);
player = new Fake { Level = 1f }; d = New(); d.Update(true, S(0)); player.Level = 0.05f; Quiet(d, 1, 2.1); middle = player.Level; d.Update(true, S(2.2));
Check("resuming a rise that is still below the floor does not raise it", middle < 0.2f && Near(player.Level, middle));
Quiet(d, 3, 7.1); Check("and the original still returns", player.Level == 1f);

// Reliability. Like the real loop, audio errors are caught and the next update tries again.
void Feed(DictationDucker d, bool active, double from, double to) { for (var t = from; t <= to + 0.0001; t += 0.02) try { d.Update(active, S(t)); } catch (System.Runtime.InteropServices.COMException) { } }
var unplugged = player = new Fake { Level = 1f }; d = New(); Talk(d, 0, 1); unplugged.Gone = true; opened = player = new Fake { Level = 1f }; Feed(d, false, 1.02, 6);
Check("an output lost while low does not keep it busy", !d.IsRestoring && States(low, raising, idle)); Feed(d, true, 6.02, 7); Check("and the next dictation lowers the new one", player.Level == 0.2f); Quiet(d, 7.02, 11.1); Check("which returns at the end", player.Level == 1f);
unplugged = player = new Fake { Level = 1f }; d = New(down: 2); Talk(d, 0, 1); unplugged.Gone = true; opened = player = new Fake { Level = 1f }; Feed(d, true, 1.02, 4.2); Check("an output lost during the fade down moves on to the new one", player.Level == 0.2f); d.Finish(atOnce: true);
player = new Fake { Level = 1f }; d = New(); Talk(d, 0, 1); player.Gone = true; Feed(d, false, 1.02, 2.5); player.Gone = false; Feed(d, false, 2.52, 6); Check("a short failure still restores", player.Level == 1f && !d.IsRestoring);
player = new Fake { Level = 1f }; d = New(); Talk(d, 0, 1); blind = true; Feed(d, true, 1.02, 3); Check("losing the media controls restores the player", player.Level == 1f); blind = false; Feed(d, true, 3.02, 4); Check("and lowers it again when they come back", player.Level == 0.2f); d.Finish(atOnce: true);
var closed = player = new Fake { Level = 1f }; d = New(); Talk(d, 0, 1); closed.Gone = paused = true; Feed(d, true, 1.02, 3); paused = false; player = new Fake { Level = 1f }; Feed(d, true, 3.02, 4); Check("closing the player and opening it again lowers the new one", player.Level == 0.2f); d.Finish(atOnce: true);
// Sleeping looks like a long gap between two updates.
player = new Fake { Level = 1f }; d = New(); Talk(d, 0, 1); Quiet(d, 3600, 3604.1); Check("sleeping while low still restores", player.Level == 1f);
d = New(); Talk(d, 0, 1); Quiet(d, 1.02, 3); Quiet(d, 3600, 3600.1); Check("sleeping during the rise ends it at the original", player.Level == 1f && !d.IsRestoring);
d = New(down: 2); Talk(d, 0, 1); Talk(d, 3600, 3600.1); held = player.Level; Quiet(d, 3601, 3605.1); Check("sleeping during the fade down ends at the floor and still restores", held == 0.2f && player.Level == 1f);

// Forced end. Dropping a ducker without finishing it is what killing the process does. The next one reads the file again.
var notes = Path.Combine(Path.GetTempPath(), $"BeQuiet.Simulation.{Guid.NewGuid():N}", "pending.json");
DictationDucker Start(double down = 0) { pending = new(notes); return New(down: down); }
void Kill() { if (File.Exists(notes)) File.Delete(notes); player = new Fake { Level = 1f }; d = Start(); Talk(d, 0, 1); d = Start(); player.Sets.Clear(); }
player = new Fake { Level = 1f }; d = Start(); Talk(d, 0, 1); var kept = File.Exists(notes); Quiet(d, 1.02, 5.1); Check("the original volume is saved only while the player is low", kept && !File.Exists(notes) && player.Level == 1f);
Kill(); held = player.Level; Quiet(d, 0, 0.1); Check("after a forced end the next run restores the player in one step", held == 0.2f && player.Level == 1f && player.Sets.Count == 1 && !File.Exists(notes));
Kill(); player.Level = 0.5f; Quiet(d, 0, 5); Check("but not if you moved the volume in between", player.Level == 0.5f && player.Sets.Count == 0 && !File.Exists(notes));
Kill(); paused = true; Quiet(d, 0, 5); held = player.Level; paused = false; Quiet(d, 5.02, 6.1); Check("a closed or paused player is restored when it plays", held == 0.2f && player.Level == 1f);
Kill(); spotify = player; app = "other"; youtube = player = new Fake { Level = 0.2f }; Quiet(d, 0, 2); Talk(d, 2.02, 3); Quiet(d, 3.02, 8); held = youtube.Level; app = "app"; player = spotify; Quiet(d, 8.02, 10); Check("another player is never mistaken for it", held == 0.2f && youtube.Sets.Count == 0 && spotify.Level == 1f);
Kill(); Talk(d, 0, 1); var silent = player.Sets.All(level => level <= 0.2f); Quiet(d, 1.02, 5.1); Check("dictating right after opening keeps it low and then restores the first original", silent && player.Level == 1f && !File.Exists(notes));
Kill(); Talk(d, 0, 1); d = Start(); Quiet(d, 0, 0.1); Check("and a second forced end still remembers it", player.Level == 1f);
Kill(); player.Level = 1f; Talk(d, 0, 1); Quiet(d, 1.02, 3); middle = player.Level; d = Start(); Quiet(d, 0, 5); Check("a forced end during the rise leaves the volume where it was", middle is > 0.2f and < 1f && player.Level == middle && !File.Exists(notes));
Kill(); Talk(d, 0, 1); player.Gone = true; Feed(d, false, 1.02, 5); player.Gone = false; Feed(d, false, 5.02, 6.1); Check("a failed restore is completed when the output comes back", player.Level == 1f && !File.Exists(notes));
Check("a damaged file recovers nothing", new[] { "", "{", "null", "[]", "{ \"app\": null }", "{ \"app\": 3 }", "{ \"app\": { \"Original\": 9, \"Lowered\": 0.2 } }", "{ \"app\": { \"Original\": 0.1, \"Lowered\": 0.2 } }" }.All(text => { File.WriteAllText(notes, text); return !new PendingVolumes(notes).Any; }));
Directory.Delete(Path.GetDirectoryName(notes)!, recursive: true); pending = null;

// Tray worker. The fake run lowers the player and restores it on the way out, like the real loop.
bool Soon(Func<bool> done) => SpinWait.SpinUntil(done, 2000);
int runs = 0, overlapping = 0, worst = 0; bool fail = false; Exception? failure = null;
void Run(Func<TimeSpan, LoopCommand> wait)
{
    worst = Math.Max(worst, Interlocked.Increment(ref overlapping)); Interlocked.Increment(ref runs);
    var d = New(); var command = LoopCommand.Exit;
    try { d.Update(true, S(0)); while ((command = wait(S(0.02))) == LoopCommand.Continue) if (fail) throw new InvalidOperationException(); }
    finally { d.Finish(atOnce: command != LoopCommand.TurnOff); Interlocked.Decrement(ref overlapping); }
}
player = new Fake { Level = 1f }; var worker = new DictationWorker(Run, error => failure = error);
Thread.Sleep(50); Check("worker starts disabled", runs == 0);
worker.Enabled = true; Check("turning on starts the loop", Soon(() => player.Level == 0.2f));
Thread.Sleep(50); player.Sets.Clear();
clock.Restart(); worker.Enabled = false; Check("turning off never blocks the caller", clock.ElapsedMilliseconds < 100);
Check("and restores the player with a quick fade", Soon(() => overlapping == 0) && player.Level == 1f && player.Sets.Count > 4);
worker.Enabled = true; Soon(() => player.Level == 0.2f); Thread.Sleep(50); worker.Enabled = false; Thread.Sleep(100); worker.Enabled = true;
Check("turning on during the restore waits for it", Soon(() => runs == 3 && player.Level == 0.2f) && worst == 1);
Thread.Sleep(50); fail = true; Check("a failure restores, disables and is reported", Soon(() => failure is not null) && player.Level == 1f && !worker.Enabled);
fail = false; worker.Enabled = true; Check("and can be turned on again", Soon(() => player.Level == 0.2f));
Thread.Sleep(50); player.Sets.Clear(); worker.Dispose(); worker.Dispose();
Check("exit waits for a one step restore and twice is safe", player.Level == 1f && player.Sets.Count == 1);

// Start with Windows, in a registry key of its own that is deleted at the end.
if (!args.Contains("--skip-registry"))
{
    const string testRoot = @"Software\BeQuiet.Simulation"; var registry = Microsoft.Win32.Registry.CurrentUser; registry.DeleteSubKeyTree(testRoot, false);
    var startup = new StartupEntry(@"C:\Some folder\BeQuiet.exe", testRoot); var elsewhere = new StartupEntry(@"D:\BeQuiet.exe", testRoot);
    Check("starting with Windows is off at first and turning it off is safe", !startup.IsOn); startup.Set(false);
    startup.Set(true); using (var run = registry.OpenSubKey(testRoot + @"\Run")!) Check("turning it on saves the quoted path", startup.IsOn && run.GetValue("BeQuiet") is "\"C:\\Some folder\\BeQuiet.exe\"");
    Check("a copy in another folder sees it off", !elsewhere.IsOn); elsewhere.Set(true); Check("and takes over when turned on", elsewhere.IsOn && !startup.IsOn); startup.Set(true);
    using (var approved = registry.CreateSubKey(testRoot + @"\Explorer\StartupApproved\Run"))
    {
        approved.SetValue("BeQuiet", new byte[] { 2, 0, 0 }); var allowed = startup.IsOn; approved.SetValue("BeQuiet", new byte[] { 3, 0, 0 });
        Check("turning it off in Task Manager is respected", allowed && !startup.IsOn); startup.Set(true); Check("and turning it on here wins", startup.IsOn && approved.GetValue("BeQuiet") is null);
    }
    // Moving the app. The entry follows only when the program it names is gone.
    string runValue() { using var run = registry.OpenSubKey(testRoot + @"\Run")!; return (string)run.GetValue("BeQuiet")!; }
    var olderExe = Path.GetTempFileName(); var older = new StartupEntry(olderExe, testRoot);
    older.Set(true); elsewhere.FollowMove(); Check("a copy that is still there keeps starting with Windows", older.IsOn);
    File.Delete(olderExe); elsewhere.FollowMove(); Check("a moved app keeps starting with Windows", elsewhere.IsOn && runValue() == "\"D:\\BeQuiet.exe\"");
    older.Set(true); using (var approved = registry.CreateSubKey(testRoot + @"\Explorer\StartupApproved\Run")) approved.SetValue("BeQuiet", new byte[] { 3, 0, 0, 0 }); elsewhere.FollowMove();
    Check("and stays off if Task Manager turned it off", !elsewhere.IsOn && runValue() == "\"D:\\BeQuiet.exe\"");
    startup.Set(false); elsewhere.FollowMove(); Check("an app that never started with Windows stays that way", !elsewhere.IsOn);
    startup.Set(false); using (var run = registry.OpenSubKey(testRoot + @"\Run")!) Check("turning it off leaves nothing behind", !startup.IsOn && run.ValueCount == 0); registry.DeleteSubKeyTree(testRoot);
}

// Start menu shortcut, in a temporary folder of its own. Windows needs an STA thread for it.
var menu = Path.Combine(Path.GetTempPath(), $"BeQuiet.Simulation.{Guid.NewGuid():N}"); var lnk = Path.Combine(menu, "beQuiet.lnk"); Exception? menuError = null;
var sta = new Thread(() => { try { StartMenuChecks(); } catch (Exception error) { menuError = error; } }); sta.SetApartmentState(ApartmentState.STA); sta.Start(); sta.Join();
Check($"the shortcut checks end without errors {menuError?.Message}", menuError is null); if (Directory.Exists(menu)) Directory.Delete(menu, recursive: true);
void StartMenuChecks()
{
    string here = Path.Combine(menu, "Ñandú folder", "BeQuiet.exe"), there = Path.Combine(menu, "BeQuiet.exe"); Directory.CreateDirectory(Path.GetDirectoryName(here)!); File.WriteAllText(here, ""); File.WriteAllText(there, "");
    var shortcut = new StartMenuShortcut(here, menu); var moved = new StartMenuShortcut(there, menu);
    Check("the Start menu is offered at first", !shortcut.Exists); shortcut.Create(); Check("adding it creates one shortcut to the app", shortcut.Exists && Directory.GetFiles(menu, "*.lnk").SequenceEqual([lnk]));
    Check("a copy in another folder is offered again", !moved.Exists); moved.Create(); Check("and takes over the same shortcut", moved.Exists && !shortcut.Exists && Directory.GetFiles(menu, "*.lnk").Length == 1);
    File.Delete(lnk); Check("deleting the shortcut offers it again", !moved.Exists); File.WriteAllText(lnk, "x"); var damaged = moved.Exists; moved.Create(); Check("a damaged shortcut can be replaced", !damaged && moved.Exists);
    shortcut.FollowMove(); Check("a copy that is still there keeps the shortcut", moved.Exists); File.Delete(there); shortcut.FollowMove(); Check("a moved app takes its shortcut along", shortcut.Exists);
    File.Delete(lnk); shortcut.FollowMove(); Check("and adds none if there was none", !File.Exists(lnk)); moved.Create();
    var clock = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 50; i++) _ = moved.Exists; Check($"looking for it is fast ({clock.Elapsed.TotalMilliseconds / 50:0.0} ms)", clock.ElapsedMilliseconds / 50 < 20);
}

// Single instance, with a name of its own so a running BeQuiet does not matter.
const string name = @"Local\BeQuiet.Simulation";
var first = SingleInstance.TryAcquire(name);
Check("a second instance is refused", first is not null && SingleInstance.TryAcquire(name) is null);
first?.Dispose(); using (var next = SingleInstance.TryAcquire(name)) Check("and allowed once the first one ends", next is not null);

// Panel position on imaginary screens, with the taskbar below, above or at the left, and the icon anywhere on it.
var sizes = new (int Width, int Height)[] { (800, 600), (1024, 600), (1280, 720), (1366, 768), (1920, 1080), (2560, 1440), (3440, 1440), (3840, 2160), (1080, 1920) };
// The main page and the longest list of apps, with the screen height that each one needs, both at 100%.
// Next to a taskbar on the left, they also need a width of 368.
var pages = new (int Height, int Screen)[] { (288, 344), (404, 460) };
int placed = 0, outside = 0, offCenter = 0, tooBig = 0, unexpected = 0;
foreach (var (page, needed) in pages)
foreach (var (width, height) in sizes)
    foreach (var scale in new[] { 1, 1.25, 1.5, 1.75, 2, 2.5, 3 })
        foreach (var (left, top) in new[] { (0, 0), (-width, 0), (1920, -300) })
            foreach (var side in new[] { "below", "above", "left" })
            {
                var bar = (int)(48 * scale); var gap = (int)Math.Round(8 * scale); var size = new System.Drawing.Size((int)(320 * scale), (int)(page * scale));
                var area = side == "below" ? new System.Drawing.Rectangle(left, top, width, height - bar) : side == "above" ? new(left, top + bar, width, height - bar) : new(left + bar, top, width - bar, height);
                for (int step = 0; step <= 40; step++)
                {
                    var along = side == "left" ? (height - 1) * step / 40 : (width - 1) * step / 40;
                    var icon = side == "below" ? new System.Drawing.Point(left + along, top + height - bar / 2) : side == "above" ? new(left + along, top + bar / 2) : new(left + bar / 2, top + along);
                    var spot = new System.Drawing.Rectangle(PanelPlacement.Above(icon, size, area, gap), size); placed++;
                    if (size.Width > area.Width || size.Height > area.Height) { tooBig++; if (height / scale >= needed && width / scale >= 368) unexpected++; if (spot.X < area.X || spot.Y < area.Y) outside++; continue; }
                    if (!area.Contains(spot)) outside++;
                    if (side != "left" && icon.X - size.Width / 2 >= area.Left + gap && icon.X + size.Width / 2 <= area.Right - gap - 1 && Math.Abs(spot.X + size.Width / 2 - icon.X) > 1) offCenter++;
                }
            }
Check($"panel stays inside the screen in {placed} positions", outside == 0 && placed > 20000);
Check("and is centered on the icon when there is room", offCenter == 0);
Check("only very small screens or very large scales cut the panel", tooBig > 0 && unexpected == 0);

// Settings from the panel.
var defaults = new DictationSettings();
Check("defaults are 15%, 0.2 s, 0.5 s and 2 s", (defaults.Floor, defaults.FadeDown, defaults.Wait, defaults.FadeUp) == (15, 0.2m, 0.5m, 2m));
Check("every time goes up to 10 s", new[] { DictationSettings.FadeDownRange, DictationSettings.WaitRange, DictationSettings.FadeUpRange }.All(range => range.Clamp(99) == 10));
Check("times move in steps of 0.1 s", DictationSettings.FadeDownRange.Step(0.4m, 1) == 0.5m && DictationSettings.FadeDownRange.Step(0.1m, -1) == 0.1m);
var whole = DictationSettings.WaitRange;
Check("whole seconds go to the next one in each direction", (whole.StepSeconds(2.4m, 1), whole.StepSeconds(2.4m, -1), whole.StepSeconds(3, 1), whole.StepSeconds(3, -1), whole.StepSeconds(2.4m, 2)) == (3m, 2m, 4m, 2m, 4m));
Check("and respect the limits", (whole.StepSeconds(0.3m, -1), whole.StepSeconds(9.5m, 3), DictationSettings.FadeDownRange.StepSeconds(0.4m, -1), DictationSettings.FadeDownRange.StepSeconds(0.1m, 1), DictationSettings.FadeUpRange.StepSeconds(1, -1)) == (0m, 10m, 0.1m, 1m, 1m));
Check("typed times accept both separators and reject the rest", DictationSettings.FadeUpRange.Parse("2,5") == 2.5m && DictationSettings.FadeUpRange.Parse("2.5") == 2.5m && DictationSettings.FadeUpRange.Parse("-2") is null && DictationSettings.FadeUpRange.Parse("a") is null);

// Excluded apps.
Check("Discord, both Teams and Zoom are excluded by default", defaults.ExcludedApps.SequenceEqual(["Discord", "ms-teams", "Teams", "Zoom"]) && defaults.Excludes("discord") && !defaults.Excludes("chrome"));
var slack = defaults.WithExcluded("slack", true);
Check("excluding an app adds it once", slack.Excludes("Slack") && slack.ExcludedApps.Count == 5 && slack.WithExcluded("SLACK", true).ExcludedApps.Count == 5);
Check("and including it again goes back", slack.WithExcluded("Slack", false) == defaults && slack != defaults);
var none = defaults.ExcludedApps.Aggregate(defaults, (current, app) => current.WithExcluded(app, false));
Check("every app can be included", none.ExcludedApps.Count == 0 && none.WithinLimits().ExcludedApps.Count == 0);
Check("the list offers the saved, default and microphone apps once", none.WithExcluded("slack", true).AppChoices(["chrome", "discord", "chrome"]).SequenceEqual(["chrome", "Discord", "ms-teams", "slack", "Teams", "Zoom"]));
var capture = new MicrophoneSession("Discord", 1).Classify(defaults);
Check("a change applies to an app that already holds the microphone", capture.Excluded == true && capture.Classify(none).Excluded == false);
Dictionary<string, MicrophoneSession> Using(DictationSettings rules, params string[] apps) => apps.ToDictionary(app => app, app => new MicrophoneSession(app, 1).Classify(rules));
var noChrome = defaults.WithExcluded("chrome", true);
Check("excluding the app in use is noticed", MicrophoneSessions.ExcludedInUse(Using(defaults, "chrome"), Using(noChrome, "chrome")) && MicrophoneSessions.ExcludedInUse(Using(defaults, "chrome", "Discord"), Using(noChrome, "chrome", "Discord")));
Check("but not while another app dictates", !MicrophoneSessions.ExcludedInUse(Using(defaults, "chrome", "claude"), Using(noChrome, "chrome", "claude")));
Check("releasing the microphone is a normal end, also when excluded at the same time", !MicrophoneSessions.ExcludedInUse(Using(defaults, "chrome"), Using(defaults)) && !MicrophoneSessions.ExcludedInUse(Using(defaults, "chrome"), Using(noChrome)));
Check("and an app that was already excluded or is included again does not count", !MicrophoneSessions.ExcludedInUse(Using(noChrome, "chrome"), Using(noChrome, "chrome")) && !MicrophoneSessions.ExcludedInUse(Using(noChrome, "chrome"), Using(defaults, "chrome")));
player = new Fake { Level = 1f }; d = New(); Talk(d, 0, 1); player.Sets.Clear(); d.Finish(atOnce: true); Quiet(d, 1.02, 6);
Check("then the volume returns in one step, without wait or fade", player.Level == 1f && player.Sets.Count == 1 && States(low, idle));
Talk(d, 6.02, 7); Check("and including the app again lowers it", player.Level == 0.2f); d.Finish(atOnce: true);
Check("an app without a name is never classified", new MicrophoneSession(null, 1).Classify(defaults).Excluded is null);

// Settings file, in a temporary folder of its own.
var folder = Path.Combine(Path.GetTempPath(), $"BeQuiet.Simulation.{Guid.NewGuid():N}"); var file = Path.Combine(folder, "inner", "settings.json");
Check("a missing file gives the defaults", SettingsFile.Load(file) == defaults);
Check("playback polling defaults to 60 ms", defaults.PlaybackPollMs == 60);
var pollRange = DictationSettings.PlaybackPollRange;
Check("polling steps by 10 ms between 20 and 200", pollRange.Step(60, 1) == 70 && pollRange.Step(20, -1) == 20
    && pollRange.Step(200, 1) == 200 && pollRange.Parse("65") == 70);
Check("polling alone changes settings", defaults != (defaults with { PlaybackPollMs = 20 }));
var custom = new DictationSettings { PlaybackPollMs = 90, Pause = true, ResumeVolume = 34, CheckUpdates = false, PauseDown = 1.2m, PauseWait = 3, PauseUp = 4, Floor = 35, FadeDown = 2.5m, Wait = 0, FadeUp = 10, ExcludedApps = ["slack", "Zoom"] }; SettingsFile.Save(file, custom); SettingsFile.Save(file, custom);
Check("saved settings come back", SettingsFile.Load(file) == custom && Directory.GetFiles(Path.GetDirectoryName(file)!).Length == 1);
File.WriteAllText(file, "{ \"floor\": 500, \"fadeDown\": -3, \"wait\": 2.26, \"unknown\": true }"); Check("values outside the limits are adjusted and missing ones use the default", SettingsFile.Load(file) == new DictationSettings { Floor = 100, FadeDown = 0.1m, Wait = 2.3m });
SettingsFile.Save(file, none); Check("excluding nothing is saved too", SettingsFile.Load(file) == none);
File.WriteAllText(file, "{ \"excludedApps\": [\" Slack.exe \", null, \"\", \"slack\", \"Discord\"] }"); Check("app names written by hand are cleaned up", SettingsFile.Load(file).ExcludedApps.SequenceEqual(["Discord", "Slack"]));
File.WriteAllText(file, "{ \"excludedApps\": null }"); Check("and a missing list gives the default apps", SettingsFile.Load(file) == defaults);
Check("a damaged file gives the defaults", new[] { "", "{", "null", "[]", "{ \"floor\": \"x\" }", "{ \"wait\": 1e99 }" }.All(text => { File.WriteAllText(file, text); return SettingsFile.Load(file) == defaults; }));
Check("new features default to Dampen with update checks", !defaults.Pause && defaults.CheckUpdates);
File.WriteAllText(file, "{ \"floor\": 21, \"wait\": 0.7 }");
Check("old settings keep their values", SettingsFile.Load(file) == defaults with { Floor = 21, Wait = 0.7m });

var transport = new Transport();
var second = new Transport();
var stopped = new Transport { Status = 5 };
var rejected = new Transport { Reject = true };
var controls = new[] { transport, second, stopped, rejected };
var pauseMode = new DictationPause(() => controls.Where(t => t.Status == 4).Select(t => t.Control()).ToList(),
    () => throw new Exception("multiple players"), null, new());
pauseMode.Update(true, S(0), defaults);
Check("pause all playing sessions", transport.Status == 5 && second.Status == 5 && stopped.Commands == 0);
pauseMode.Update(false, S(1), defaults);
pauseMode.Update(true, S(1.3), defaults);
pauseMode.Update(false, S(2), defaults);
pauseMode.Update(false, S(2.49), defaults);
Check("another dictation resets the wait", transport.Commands == 1 && rejected.Commands == 1);
second.Status = 4;
pauseMode.Update(false, S(2.5), defaults);
Check("resume only successful pauses still paused", transport.Status == 4 && second.Commands == 1 && stopped.Commands == 0 && rejected.Commands == 1);

// A first Play in another app must work even when the microphone stays open.
var initial = new Transport();
var later = new Transport { Status = 5 };
var snapshots = 0;
var once = new DictationPause(() =>
{
    snapshots++;
    return new[] { initial, later }.Where(t => t.Status == 4).Select(t => t.Control()).ToList();
}, () => null, null, new());
once.Update(true, S(0), defaults);
later.Status = 4;
once.Update(true, S(0.5), defaults);
once.Update(false, S(1), defaults);
initial.Status = 4;
once.Update(false, S(1.2), defaults);
initial.Status = 5;
once.Update(true, S(1.3), defaults);
once.Update(false, S(2), defaults);
once.Update(false, S(2.5), defaults);
Check("first Play works in a new app and a brief microphone gap keeps the same snapshot",
    snapshots == 1 && later.Commands == 0 && later.Status == 4);
Check("manual playback during the wait releases the original session", initial.Commands == 1 && initial.Status == 5);
once.Update(true, S(3), defaults);
Check("the next dictation pauses what is now playing", later.Commands == 1 && later.Status == 5);
once.Finish();

var audio = new Fake { Level = 0.8f };
pauseMode = new DictationPause(() => transport.Status == 4 ? [transport.Control()] : [],
    () => new Player("music", audio, ""), null, new());
void TickPause(bool talk, double time) => pauseMode.Update(talk, S(time), defaults);
TickPause(true, 0); TickPause(true, 0.1);
Check("a single matched player fades down", Near(audio.Level, 0.4));
TickPause(true, 0.2);
Check("paused volume is restored", transport.Status == 5 && Near(audio.Level, 0.8));
TickPause(false, 1); TickPause(false, 1.5);
Check("playback resumes at 50% by default", Near(audio.Level, 0.5));
TickPause(false, 2.5);
Check("resuming fades in", transport.Status == 4 && Near(audio.Level, 0.65));
TickPause(false, 3.5);
Check("pause fade ends at original", Near(audio.Level, 0.8));
TickPause(true, 4); TickPause(true, 4.3); pauseMode.Finish();
Check("switching mode resumes immediately", transport.Status == 4 && Near(audio.Level, 0.8));
TickPause(true, 5); TickPause(true, 5.1); TickPause(false, 5.11); pauseMode.Finish();
Check("short dictation leaves playback intact", transport.Status == 4 && Near(audio.Level, 0.8));

TickPause(true, 6); TickPause(true, 6.3);
transport.Status = 4;
TickPause(true, 6.6);
transport.Status = 5;
pauseMode.Finish();
Check("manual play followed by pause stays paused", transport.Status == 5);

transport.Status = 4;
audio.Level = 0.3f;
TickPause(true, 7); TickPause(true, 7.3); TickPause(false, 8); TickPause(false, 8.5);
Check("resume never raises a quiet session", transport.Status == 4 && Near(audio.Level, 0.3));
audio.Level = 0.8f;
TickPause(true, 9); TickPause(true, 9.3);
transport.Status = 2;
TickPause(false, 10);
transport.Status = 5;
pauseMode.Update(false, S(10.5), defaults with { ResumeVolume = 20 });
Check("transient status preserves the pause and custom start", transport.Status == 4 && Near(audio.Level, 0.2));
pauseMode.Finish();
TickPause(true, 11); TickPause(true, 11.3); TickPause(false, 12);
transport.Reject = true;
TickPause(false, 12.5);
Check("a rejected resume restores the volume", transport.Status == 5 && Near(audio.Level, 0.8));
transport.Reject = false;
TickPause(false, 12.8);
Check("a rejected Play gets one retry", transport.Status == 4 && Near(audio.Level, 0.8));
Check("resume volume stays within range", (defaults with { ResumeVolume = 105 }).WithinLimits().ResumeVolume == 100
    && (defaults with { ResumeVolume = -1 }).WithinLimits().ResumeVolume == 0);
Check("staging probe cleans up and handles unavailable folders", ReleaseUpdate.CanStage(file)
    && Directory.GetFiles(Path.GetDirectoryName(file)!).Length == 1 && !ReleaseUpdate.CanStage(Path.Combine(file, "test.exe")));

// Two apps with independent audio sessions, including staggered starts after Pause.
var browser = new Fake { Level = 0.8f };
var music = new Fake { Level = 0.65f };
var tracks = new List<MediaPlayer> { new("Chrome", 4), new("Spotify!App", 4) };
var outputs = new List<AudioSession>
{
    new("tab", "chrome", 10, null, browser.Level, 1),
    new("song", "Spotify", 11, "Spotify!App", music.Level, 2)
};
var groupNotes = new PendingVolumes();
var group = new DampenGroup(() => [.. tracks], _ => outputs, id => id == "tab" ? browser : music,
    () => defaults, _ => { }, null, groupNotes);
group.Update(true, S(0)); group.Update(true, S(0.2));
Check("Dampen lowers Chrome and Spotify on different outputs", Near(browser.Level, 0.15) && Near(music.Level, 0.15));
var switchLevels = new List<float>();
PlaybackControl Handoff(string id, Fake source)
{
    int status = 4;
    return new(new object(), () => status, play =>
    {
        switchLevels.Add(source.Level);
        status = play ? 4 : 5;
        return true;
    }, id);
}
var chromeControl = Handoff("Chrome", browser);
var spotifyControl = Handoff("Spotify!App", music);
var handoff = new DictationPause(() => new[] { chromeControl, spotifyControl }.Where(c => c.Status() == 4).ToList(),
    () => new Player("Chrome", browser, ""), null, groupNotes);
handoff.TakeOver(() => group.Finish(true));
Check("both pause before either volume comes back", switchLevels.Count == 2 && switchLevels.All(level => Near(level, 0.15))
    && Near(browser.Level, 0.8) && Near(music.Level, 0.65) && !groupNotes.Any);
tracks[0] = new("Chrome", 5);
tracks[1] = new("Spotify!App", 5);
handoff.Finish(group, S(0.3));
Check("Pause to Dampen sets both floors before either Play", switchLevels.Count == 4
    && switchLevels.Skip(2).All(level => Near(level, 0.15)));
tracks[0] = new("Chrome", 4);
group.Update(true, S(0.32));
Check("a delayed Spotify status does not undo pre-lowering", Near(music.Level, 0.15));
tracks[1] = new("Spotify!App", 4);
group.Update(true, S(0.4));
group.Finish(true);
Check("both original levels survive a round trip", Near(browser.Level, 0.8) && Near(music.Level, 0.65) && !groupNotes.Any);
tracks.RemoveAt(1);
group.Update(true, S(1)); group.Update(true, S(1.2));
tracks.Add(new("Spotify!App", 4));
group.Update(true, S(1.4));
Check("a late Spotify session also goes low", Near(browser.Level, 0.15) && Near(music.Level, 0.15));
group.Update(false, S(2)); group.Update(false, S(4.5));
Check("each player gets its original volume back", Near(browser.Level, 0.8) && Near(music.Level, 0.65));
spotifyControl.Send(false);
tracks.RemoveAt(1);
group.Update(true, S(5)); group.Update(true, S(5.2));
handoff.TakeOver(() => group.Finish(true));
Check("one player pauses at the Dampen floor", Near(switchLevels.Last(), 0.15) && Near(browser.Level, 0.8));
handoff.Update(false, S(6), defaults); handoff.Update(false, S(6.5), defaults);
Check("50% applies only to Play after switching modes", Near(switchLevels.Last(), 0.5));
handoff.Update(false, S(8.5), defaults);
Check("switching preserves the original level", Near(browser.Level, 0.8));
tracks.Add(new("Spotify!App", 4));
outputs.Add(new("other", "chrome", 12, null, 1, 2));
group.Update(true, S(9)); group.Update(true, S(9.2));
Check("ambiguous Chrome is skipped without blocking Spotify", Near(browser.Level, 0.8) && Near(music.Level, 0.15));
group.Finish(true);
outputs.RemoveAt(2);
tracks.Add(new("Chrome.Profile", 4));
Check("two app IDs cannot claim the same audio session", PlaybackSessions.SelectAll(tracks, outputs).Count == 1
    && PlaybackSessions.SelectAll(tracks, outputs).ContainsKey("Spotify!App"));

tracks.Clear();
tracks.Add(new("Spotify!App", 4));
group.Update(true, S(10)); group.Update(true, S(10.2));
tracks.Add(new("Chrome", 4));
group.Update(true, S(10.22));
Check("the default scan waits for 60 ms", Near(browser.Level, 0.8) && Near(music.Level, 0.15));
group.Update(true, S(10.26));
Check("Chrome starting alongside Spotify is lowered at the next 60 ms scan", Near(browser.Level, 0.15) && Near(music.Level, 0.15));
group.Finish(true);

tracks.Clear();
tracks.Add(new("Chrome", 5));
spotifyControl.Send(false);
handoff.Update(true, S(11), defaults);
handoff.Update(true, S(11.3), defaults);
handoff.Finish(group, S(12));
Check("one paused player starts at the Dampen floor", Near(switchLevels.Last(), 0.15));
group.Finish(true);
Check("the single player's original survives the switch", Near(browser.Level, 0.8));
browser.Level = 0.08f;
handoff.Update(true, S(13), defaults);
handoff.Update(true, S(13.3), defaults);
handoff.Finish(group, S(14));
Check("a quiet player stays quiet before Play", Near(switchLevels.Last(), 0.08));
group.Finish(true);
browser.Level = 0.8f;
var delayed = new DampenGroup(() => [.. tracks], inactive => inactive ? [] : outputs,
    _ => browser, () => defaults, _ => { }, null, groupNotes);
handoff.Update(true, S(15), defaults);
handoff.Update(true, S(15.3), defaults);
handoff.Finish(delayed, S(16));
tracks[0] = new("Chrome", 4);
delayed.Update(true, S(16.02));
Check("a session created after Play skips the fade down", Near(browser.Level, 0.15));
delayed.Finish(true);

handoff.Update(true, S(17), defaults);
handoff.Update(true, S(17.1), defaults);
browser.Sets.Clear();
handoff.Finish(group, S(17.1));
Check("switching during a Pause fade never restores loud playback", browser.Sets.Count == 1 && Near(browser.Level, 0.15));
group.Finish(true);
Check("the interrupted fade still restores on exit", Near(browser.Level, 0.8) && !groupNotes.Any);

// Exercise the update path using only temporary files and a fake launch.
var payload = new byte[] { 1, 2, 3 };
var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload));
var metadata = System.Text.Json.JsonSerializer.Serialize(new { tag_name = "v1.2.0", draft = false, prerelease = false,
    assets = new[] { new { name = "beQuiet.exe", digest = "sha256:" + digest } } });
var release = ReleaseUpdate.Parse(metadata, new Version(1, 1, 0))!;
Check("only newer stable versions with a digest", release.Matches(payload) && !release.Matches([0])
    && ReleaseUpdate.Parse(metadata, new Version(1, 2, 0)) == null
    && ReleaseUpdate.Parse(metadata.Replace("sha256:", "other:"), new Version(1, 0, 0)) == null
    && ReleaseUpdate.Parse(metadata.Replace("false", "true"), new Version(1, 0, 0)) == null);
File.WriteAllText(file, "original");
try { release.Replace(file, payload, _ => throw new IOException()); } catch (IOException) { }
Check("a failed restart rolls back", File.ReadAllText(file) == "original");
release.Replace(file, payload, id => Check("backup exists until restart", File.ReadAllText($"{file}.{id}.old") == "original"));
Check("update preserves the path", release.Matches(File.ReadAllBytes(file)));
Directory.Delete(folder, recursive: true);

class Transport
{
    public int Status = 4, Commands;
    public bool Reject;
    public PlaybackControl Control() => new(this, () => Status, play =>
    {
        Commands++;
        if (!Reject) Status = play ? 4 : 5;
        return !Reject;
    }, "music");
}

class Fake : ISimpleAudioVolume
{
    public float Level; public int ChangeAfter = -1; public bool Throw, Gone; public List<float> Sets = new(); int reads;
    void Fail() { if (Gone) throw new System.Runtime.InteropServices.COMException("The device is gone.", unchecked((int)0x88890004)); }
    public void SetMasterVolume(float level, IntPtr context) { Fail(); Level = level; Sets.Add(level); if (Throw && Sets.Count == 3) throw new System.Runtime.InteropServices.COMException(); }
    public float GetMasterVolume() { Fail(); if (ChangeAfter > 0 && Sets.Count == ChangeAfter && ++reads == 2) Level = 0.9f; return Level; }
}
