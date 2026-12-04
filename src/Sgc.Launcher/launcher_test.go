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
		"helper": {"-o", filepath.Join(folder, "T.Elevated.Helper.exe"), "./testdata/helper"}} {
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

func TestTheHelperEndsWithTheLauncher(t *testing.T) {
	launcher, _ := build(t)
	out := filepath.Join(t.TempDir(), "got.txt")
	cmd := exec.Command(launcher, out, "wait")
	if err := cmd.Start(); err != nil {
		t.Fatal(err)
	}
	var head string
	for end := time.Now().Add(30 * time.Second); head == "" && time.Now().Before(end); time.Sleep(50 * time.Millisecond) {
		b, _ := os.ReadFile(out)
		head = string(b)
	}
	first, _, _ := strings.Cut(head, "\n")
	pid, err := strconv.Atoi(strings.TrimPrefix(first, "pid="))
	if err != nil {
		cmd.Process.Kill()
		t.Fatalf("the helper did not start: %q", head)
	}
	h, err := syscall.OpenProcess(syscall.SYNCHRONIZE, false, uint32(pid))
	if err != nil {
		t.Fatal(err)
	}
	defer syscall.CloseHandle(h)
	cmd.Process.Kill()
	cmd.Wait()
	if e, _ := syscall.WaitForSingleObject(h, 10000); e != syscall.WAIT_OBJECT_0 {
		t.Error("the helper went on after the launcher had ended")
	}
}

func TestNoHelperIsARefusal(t *testing.T) {
	launcher, folder := build(t)
	if err := os.Remove(filepath.Join(folder, "T.Elevated.Helper.exe")); err != nil {
		t.Fatal(err)
	}
	err := exec.Command(launcher).Run()
	if e, ok := err.(*exec.ExitError); !ok || e.ExitCode() != refused {
		t.Errorf("%v", err)
	}
}
