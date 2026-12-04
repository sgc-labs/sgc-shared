// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"os"
	"os/exec"
	"path/filepath"
	"reflect"
	"runtime"
	"strconv"
	"strings"
	"syscall"
	"testing"
	"time"
	"unsafe"
)

func TestArgumentsAreTheRestOfTheLineAsWritten(t *testing.T) {
	for in, want := range map[string]string{
		`"C:\Program Files\A\X.exe" --pipe a --op b`: ` --pipe a --op b`,
		`C:\A\X.exe --remove-for-uninstall`:          ` --remove-for-uninstall`,
		`C:\A\X.exe`:                                 ``,
		`"C:\A B\X.exe"`:                             ``,
		`"C:\A B"\X.exe	"one ""two"  three" `:        `	"one ""two"  three" `,
		``:                                           ``,
	} {
		if got := syscall.UTF16ToString(append(arguments(wide(in)), 0)); got != want {
			t.Errorf("%s: %q, want %q", in, got, want)
		}
	}
}

func TestTheHelperIsTheOneFileBesideIt(t *testing.T) {
	h, f, ok := helperBeside(`C:\Program Files\PuddleJumper\current\PuddleJumper.Elevated.exe`)
	if !ok || h != `C:\Program Files\PuddleJumper\current\PuddleJumper.Elevated.Helper.exe` || f != `C:\Program Files\PuddleJumper\current` {
		t.Error(h, f, ok)
	}
	for _, bad := range []string{``, `X.exe`, `\\server\share\X.exe`, `\\?\C:\a\X.exe`, `C:X.exe`, `C:\X.exe`, `C:\a\X.dll`, `C:\a\X`, `1:\a\X.exe`} {
		if _, _, ok := helperBeside(bad); ok {
			t.Errorf("%q was accepted", bad)
		}
	}
}

func TestTheEnvironmentIsFixed(t *testing.T) {
	want := []string{
		`ComSpec=C:\Windows\System32\cmd.exe`, `DOTNET_EnableDiagnostics=0`, `PATH=C:\Windows\System32;C:\Windows`, `PATHEXT=.COM;.EXE`, `SystemDrive=C:`,
		`SystemRoot=C:\Windows`, `TEMP=C:\Windows\SystemTemp`, `TMP=C:\Windows\SystemTemp`, `windir=C:\Windows`,
	}
	if got := environment(`C:\Windows`, `C:\Windows\System32`); !reflect.DeepEqual(got, want) {
		t.Errorf("%q", got)
	}
	if got := block([]string{`A=1`, `B=2`}); !reflect.DeepEqual(got, []uint16{'A', '=', '1', 0, 'B', '=', '2', 0, 0}) {
		t.Error(got)
	}
}

// The launcher and a stand-in helper, built as the real ones are named, in a folder with a space in its name.
func build(t *testing.T) (launcher, folder string) {
	t.Helper()
	folder = filepath.Join(t.TempDir(), "in stall")
	launcher = filepath.Join(folder, "T.Elevated.exe")
	goExe := filepath.Join(runtime.GOROOT(), "bin", "go.exe")
	for out, args := range map[string][]string{launcher: {"-ldflags=-s -w -buildid= -H=windowsgui", "-o", launcher, "."},
		"helper": {"-ldflags=-H=windowsgui", "-o", filepath.Join(folder, "T.Elevated.Helper.exe"), "./testdata/helper"}} {
		if b, err := exec.Command(goExe, append([]string{"build", "-trimpath", "-buildvcs=false"}, args...)...).CombinedOutput(); err != nil {
			t.Fatalf("%s: %v %s", out, err, b)
		}
	}
	return launcher, folder
}

// Every variable measured to reach an elevated program from HKCU\Environment (#183), and more of the kind.
func hostile(dir string) []string {
	return []string{
		`CORECLR_ENABLE_PROFILING=1`, `CORECLR_PROFILER={11111111-2222-3333-4444-555555555555}`, `CORECLR_PROFILER_PATH=` + dir + `\evil.dll`, `CORECLR_PROFILER_PATH_64=` + dir + `\evil.dll`,
		`COR_ENABLE_PROFILING=1`, `COR_PROFILER={11111111-2222-3333-4444-555555555555}`, `COR_PROFILER_PATH=` + dir + `\evil.dll`,
		`DOTNET_GCPath=` + dir + `\evil.dll`, `DOTNET_GCName=evil.dll`, `COMPlus_GCName=evil.dll`, `DOTNET_STARTUP_HOOKS=` + dir + `\evil.dll`, `DOTNET_ADDITIONAL_DEPS=` + dir,
		`COREHOST_TRACE=1`, `COREHOST_TRACEFILE=` + dir + `\trace.txt`, `DOTNET_HOST_TRACE=1`, `DOTNET_HOST_TRACEFILE=` + dir + `\trace.txt`, `DOTNET_EnableEventPipe=1`, `DOTNET_EventPipeOutputPath=` + dir + `\e.nettrace`,
		`DOTNET_EnableDiagnostics=1`, `DOTNET_DiagnosticPorts=evil`, `DOTNET_ROOT=` + dir, `DOTNET_BUNDLE_EXTRACT_BASE_DIR=` + dir, `__COMPAT_LAYER=WinXPSp3`,
		`PATH=` + dir, `PATHEXT=.EVIL`, `TEMP=` + dir, `TMP=` + dir, `ComSpec=` + dir + `\evil.exe`, `ProgramData=` + dir, `windir=` + dir, `SystemDrive=Q:`, `SystemRoot=` + dir,
		`GODEBUG=inittrace=1,gctrace=1`, `GOTRACEBACK=crash`, `GOGC=1`, `GOMAXPROCS=1`, `PJMARK=1`,
	}
}

func TestAHostileEnvironmentDoesNotReachTheHelper(t *testing.T) {
	launcher, folder := build(t)
	evil := t.TempDir()
	out := filepath.Join(t.TempDir(), "what it got.txt")
	cmd := exec.Command(launcher, out, "--pipe", "a b", "--op", `quo"ted\`, "")
	cmd.Dir, cmd.Env = evil, hostile(evil)
	err := cmd.Run()
	if e, ok := err.(*exec.ExitError); !ok || e.ExitCode() != 37 {
		t.Fatalf("the helper's exit code did not come back: %v", err)
	}
	b, err := os.ReadFile(out)
	if err != nil {
		t.Fatal(err)
	}
	head, vars, _ := strings.Cut(string(b), "--\n")
	windows, system := pathFrom(getSystemWindowsDirectory, false), pathFrom(getSystemDirectory, false)
	if got := strings.Split(strings.TrimSpace(vars), "\n"); !reflect.DeepEqual(got, environment(windows, system)) {
		t.Errorf("the helper's environment is not the fixed one:\n%s", vars)
	}
	for _, want := range []string{"cwd=" + folder + "\n", "exe=" + filepath.Join(folder, "T.Elevated.Helper.exe") + "\n", "parent=" + strconv.Itoa(cmd.Process.Pid) + "\n", "extension=1\n", "images=7\n",
		"args=" + `["` + strings.ReplaceAll(out, `\`, `\\`) + `" "--pipe" "a b" "--op" "quo\"ted\\" ""]` + "\n"} {
		if !strings.Contains(head, want) {
			t.Errorf("not %q in:\n%s", want, head)
		}
	}
	if left, _ := os.ReadDir(evil); len(left) != 0 {
		t.Errorf("something was written where the environment said: %v", left)
	}
}

// The collector, run as often as it can be and wiping what it frees, must not reach what
// CreateProcessW is given: the person's own variables decide it for an elevated launcher.
func TestTheMitigationsSurviveAHostileCollector(t *testing.T) {
	launcher, _ := build(t)
	for i := range 20 {
		out := filepath.Join(t.TempDir(), "got.txt")
		cmd := exec.Command(launcher, out)
		cmd.Env = []string{`GOMEMLIMIT=1`, `GOGC=1`, `GODEBUG=clobberfree=1,gcstoptheworld=2`}
		if code := exitCode(cmd.Run()); code != 37 {
			t.Fatalf("run %d: exit code %d", i, code)
		}
		if b, _ := os.ReadFile(out); !strings.Contains(string(b), "\nextension=1\nimages=7\n") {
			t.Fatalf("run %d: the mitigations are not the launcher's:\n%s", i, b)
		}
	}
}

func exitCode(err error) int {
	if e, ok := err.(*exec.ExitError); ok {
		return e.ExitCode()
	}
	return -1
}

func TestTheHelperInheritsNoHandle(t *testing.T) {
	launcher, folder := build(t)
	name := filepath.Join(t.TempDir(), "held open.txt")
	f, err := os.Create(name)
	if err != nil {
		t.Fatal(err)
	}
	defer f.Close()
	h := syscall.Handle(f.Fd())
	if err := syscall.SetHandleInformation(h, syscall.HANDLE_FLAG_INHERIT, syscall.HANDLE_FLAG_INHERIT); err != nil {
		t.Fatal(err)
	}
	heldBy := func(program string) bool {
		out := filepath.Join(t.TempDir(), "got.txt")
		cmd := exec.Command(program, out, "handle", strconv.Itoa(int(h)))
		cmd.SysProcAttr = &syscall.SysProcAttr{AdditionalInheritedHandles: []syscall.Handle{h}}
		if code := exitCode(cmd.Run()); code != 37 {
			t.Fatalf("%s: exit code %d", program, code)
		}
		b, _ := os.ReadFile(out)
		return strings.Contains(string(b), `\held open.txt`+"\n")
	}
	if !heldBy(filepath.Join(folder, "T.Elevated.Helper.exe")) {
		t.Fatal("the check can see nothing: a program started with the handle does not have it")
	}
	if heldBy(launcher) {
		t.Error("the helper has a handle the launcher was given")
	}
}

// The helper that waits: the launcher's command, and the process ids of the helper and of what the helper started.
func startWaiting(t *testing.T, launcher string) (cmd *exec.Cmd, helper, child syscall.Handle) {
	t.Helper()
	out := filepath.Join(t.TempDir(), "got.txt")
	cmd = exec.Command(launcher, out, "wait")
	if err := cmd.Start(); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { cmd.Process.Kill(); cmd.Wait() })
	t.Cleanup(func() { endProgramsOf(filepath.Join(filepath.Dir(launcher), "T.Elevated.Helper.exe")) }) // the helper and its "sleep" child, even when this fails early
	var head string
	for end := time.Now().Add(30 * time.Second); head == "" && time.Now().Before(end); time.Sleep(50 * time.Millisecond) {
		b, _ := os.ReadFile(out)
		head = string(b)
	}
	handles := []syscall.Handle{0, 0}
	for i, key := range []string{"pid=", "child="} {
		line, _, _ := strings.Cut(head[max(0, strings.Index(head, key)):], "\n")
		pid, err := strconv.Atoi(strings.TrimPrefix(line, key))
		if err != nil || pid == 0 {
			t.Fatalf("no %s in %q", key, head)
		}
		h, err := syscall.OpenProcess(syscall.SYNCHRONIZE|syscall.PROCESS_TERMINATE, false, uint32(pid))
		if err != nil {
			t.Fatal(err)
		}
		handles[i] = h
		t.Cleanup(func() {
			syscall.TerminateProcess(h, 1)
			syscall.WaitForSingleObject(h, 5000) // its file is deleted with the test's folder
			syscall.CloseHandle(h)
		})
	}
	return cmd, handles[0], handles[1]
}

func TestTheHelperEndsWithTheLauncherAndWhatTheHelperStartedGoesOn(t *testing.T) {
	launcher, _ := build(t)
	cmd, helper, child := startWaiting(t, launcher)
	cmd.Process.Kill()
	cmd.Wait()
	if e, _ := syscall.WaitForSingleObject(helper, 10000); e != syscall.WAIT_OBJECT_0 {
		t.Error("the helper went on after the launcher had ended")
	}
	if e, _ := syscall.WaitForSingleObject(child, 1000); e != syscall.WAIT_TIMEOUT {
		t.Error("a program the helper had started ended with the launcher")
	}
}

// Ends every process whose program is exactly this file (the stand-in helper, and the "sleep" copy of it that it starts), and waits for them,
// so that a test that fails leaves nothing running and its folder can be deleted.
func endProgramsOf(file string) {
	snap, err := syscall.CreateToolhelp32Snapshot(syscall.TH32CS_SNAPPROCESS, 0)
	if err != nil {
		return
	}
	defer syscall.CloseHandle(snap)
	query := kernel32.NewProc("QueryFullProcessImageNameW")
	entry := syscall.ProcessEntry32{}
	entry.Size = uint32(unsafe.Sizeof(entry))
	for err = syscall.Process32First(snap, &entry); err == nil; err = syscall.Process32Next(snap, &entry) {
		h, e := syscall.OpenProcess(syscall.SYNCHRONIZE|syscall.PROCESS_TERMINATE|0x1000, false, entry.ProcessID) // 0x1000: query limited information
		if e != nil {
			continue
		}
		buf, n := make([]uint16, 1024), uint32(1024)
		if r, _, _ := query.Call(uintptr(h), 0, uintptr(unsafe.Pointer(&buf[0])), uintptr(unsafe.Pointer(&n))); r != 0 && strings.EqualFold(syscall.UTF16ToString(buf[:n]), file) {
			syscall.TerminateProcess(h, 1)
			syscall.WaitForSingleObject(h, 5000)
		}
		syscall.CloseHandle(h)
	}
}

// The launcher is ended at every moment of its start: no helper may be left, running or
// suspended. Windows will not delete the file of a program that is still there.
// The kills are spread over the time one whole run takes (measured first, so a slow
// machine is not given a window that is too short), and the test fails when no helper
// was seen started at all, because then it would have checked nothing.
func TestNoHelperIsLeftWheneverTheLauncherIsEnded(t *testing.T) {
	launcher, folder := build(t)
	helper := filepath.Join(folder, "T.Elevated.Helper.exe")
	t.Cleanup(func() { endProgramsOf(helper) }) // runs on failure too, before the test's folder is deleted
	run := func(out string) *exec.Cmd { return exec.Command(launcher, out, "handle", "0") }
	run(filepath.Join(t.TempDir(), "warm.txt")).Run()
	began := time.Now()
	run(filepath.Join(t.TempDir(), "timed.txt")).Run()
	whole := max(time.Since(began), 5*time.Millisecond)
	const runs = 150
	seen := 0
	for i := range runs {
		out := filepath.Join(t.TempDir(), "got.txt")
		cmd := run(out)
		if err := cmd.Start(); err != nil {
			t.Fatal(err)
		}
		for until := time.Now().Add(whole * 12 / 10 * time.Duration(i) / runs); time.Now().Before(until); {
		}
		cmd.Process.Kill()
		cmd.Wait()
		moved, first := false, true
		for end := time.Now().Add(5 * time.Second); !moved && time.Now().Before(end); time.Sleep(5 * time.Millisecond) {
			f, err := os.OpenFile(helper, os.O_WRONLY, 0)
			if moved = err == nil; moved {
				f.Close()
			} else if first {
				seen++ // the file was in use at the first try: a helper had been started and was still there
			}
			first = false
		}
		if _, err := os.Stat(out); err == nil {
			seen++ // or it had got far enough to write what it was given
		}
		if !moved {
			endProgramsOf(helper)
			t.Fatalf("run %d: a helper is left after its launcher was ended", i)
		}
	}
	t.Logf("a helper was seen started in %d of %d runs; one whole run takes %v", seen, runs, whole)
	if seen == 0 {
		t.Fatalf("no helper was seen started in %d runs (one whole run takes %v): nothing was checked", runs, whole)
	}
}

func TestAHelperThatCannotBeStartedIsNotTheHelpersOwnRefusal(t *testing.T) {
	launcher, folder := build(t)
	helper := filepath.Join(folder, "T.Elevated.Helper.exe")
	if err := os.WriteFile(helper, []byte("not a program"), 0o600); err != nil {
		t.Fatal(err)
	}
	if code := exitCode(exec.Command(launcher).Run()); code != 3 {
		t.Errorf("a file that is not a program: exit code %d", code)
	}
	if err := os.Remove(helper); err != nil {
		t.Fatal(err)
	}
	if code := exitCode(exec.Command(launcher).Run()); code != 3 {
		t.Errorf("no helper: exit code %d", code)
	}
}

// Started as the launcher (TestLibrariesComeFromSystem32AloneOnceItRuns), this test program
// does what the launcher does, and ends with what happened to a library beside it.
func TestMain(m *testing.M) {
	if len(os.Args) == 3 && os.Args[2] == "as-the-launcher" {
		load := kernel32.NewProc("LoadLibraryW")
		name := append(wide("sgcprobe.dll"), 0)
		before, _, _ := load.Call(uintptr(unsafe.Pointer(&name[0])))
		if before == 0 {
			os.Exit(70) // the check can see nothing
		}
		syscall.FreeLibrary(syscall.Handle(before))
		if run() != 37 {
			os.Exit(71)
		}
		if after, _, _ := load.Call(uintptr(unsafe.Pointer(&name[0]))); after != 0 {
			os.Exit(72)
		}
		os.Exit(73)
	}
	os.Exit(m.Run())
}

func TestLibrariesComeFromSystem32AloneOnceItRuns(t *testing.T) {
	launcher, folder := build(t)
	self, err := os.Executable()
	if err != nil {
		t.Fatal(err)
	}
	for to, from := range map[string]string{launcher: self, filepath.Join(folder, "sgcprobe.dll"): filepath.Join(pathFrom(getSystemDirectory, false), "version.dll")} {
		b, err := os.ReadFile(from)
		if err == nil {
			err = os.WriteFile(to, b, 0o600)
		}
		if err != nil {
			t.Fatal(err)
		}
	}
	if code := exitCode(exec.Command(launcher, filepath.Join(t.TempDir(), "got.txt"), "as-the-launcher").Run()); code != 73 {
		t.Errorf("exit code %d (70: no library beside a program is ever loaded, 71: the helper did not run, 72: one was loaded after the launcher's start)", code)
	}
}
