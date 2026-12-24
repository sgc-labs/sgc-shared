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
// Elevated, as on GitHub's machines, the folder is one only administrators can change, or the launcher would refuse it.
func build(t *testing.T) (launcher, folder string) {
	t.Helper()
	folder = filepath.Join(t.TempDir(), "in stall")
	if elevated() {
		folder = filepath.Join(adminOnlyDir(t, ""), "in stall")
	}
	// Cleanups run last-first, so this runs after the helpers are ended and before the test folder's removal.
	// A just-ended program, or a scanner checking a fresh build, can hold a file longer than Go's removal waits.
	t.Cleanup(func() { removeAllRetrying(folder, 15*time.Second) })
	launcher = filepath.Join(folder, "T.Elevated.exe")
	goExe := filepath.Join(runtime.GOROOT(), "bin", "go.exe")
	for out, args := range map[string][]string{launcher: {"-ldflags=-s -w -buildid= -H=windowsgui", "-o", launcher, "."},
		"helper": {"-ldflags=-H=windowsgui", "-o", filepath.Join(folder, "T.Elevated.Helper.exe"), "./testdata/helper"}} {
		if b, err := exec.Command(goExe, append([]string{"build", "-trimpath", "-buildvcs=false"}, args...)...).CombinedOutput(); err != nil {
			t.Fatalf("%s: %v %s", out, err, b)
		}
	}
	adminOnly(t, folder)
	return launcher, folder
}

// Every variable measured to reach an elevated program from HKCU\Environment, and more of the kind.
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
	cmd := exec.Command(launcher, "--pipe", out, "--pipe", "a b", "--op", `quo"ted\`, "")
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
		cmd := exec.Command(launcher, "--pipe", out)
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
		cmd := exec.Command(program, "--pipe", out, "handle", strconv.Itoa(int(h)))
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

// A helper started in "wait" mode through the launcher, and what the test may hold of it.
type waiting struct {
	cmd           *exec.Cmd
	out           string
	pid, childPid uint32
	helper, child syscall.Handle // the helper with query-limited information and synchronise, its child with synchronise alone
}

// startWaiting starts the launcher in front of a helper that starts a program of its own and waits.
// Neither can be ended by this test (that is the point), so its clean-up asks both to end, through
// files they wait for, and waits until they have.
func startWaiting(t *testing.T, launcher string) *waiting {
	t.Helper()
	w := &waiting{out: filepath.Join(t.TempDir(), "got.txt")}
	w.cmd = exec.Command(launcher, "--pipe", w.out, "wait")
	if err := w.cmd.Start(); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { w.cmd.Process.Kill(); w.cmd.Wait() })
	t.Cleanup(func() { // the helper and its "sleep" child, even when this fails early; their files are deleted with the test's folders
		os.WriteFile(w.out+".stop", nil, 0o600)
		os.WriteFile(w.out+".child-stop", nil, 0o600)
		waitForProgramsOf(filepath.Join(filepath.Dir(launcher), "T.Elevated.Helper.exe"))
	})
	var head string
	for end := time.Now().Add(30 * time.Second); head == "" && time.Now().Before(end); time.Sleep(50 * time.Millisecond) {
		b, _ := os.ReadFile(w.out)
		head = string(b)
	}
	pids := []uint32{0, 0}
	for i, key := range []string{"pid=", "child="} {
		line, _, _ := strings.Cut(head[max(0, strings.Index(head, key)):], "\n")
		pid, err := strconv.Atoi(strings.TrimPrefix(line, key))
		if err != nil || pid == 0 {
			t.Fatalf("no %s in %q", key, head)
		}
		pids[i] = uint32(pid)
	}
	w.pid, w.childPid = pids[0], pids[1]
	var err error
	if w.helper, err = syscall.OpenProcess(syscall.SYNCHRONIZE|queryLimited, false, w.pid); err != nil {
		t.Fatalf("the helper cannot be looked at as the app looks at it: %v", err)
	}
	t.Cleanup(func() { syscall.CloseHandle(w.helper) })
	if w.child, err = syscall.OpenProcess(syscall.SYNCHRONIZE, false, w.childPid); err != nil {
		t.Fatalf("the helper's child cannot be waited for: %v", err)
	}
	t.Cleanup(func() { syscall.CloseHandle(w.child) })
	return w
}

func TestTheHelperGoesOnWhenTheLauncherIsEnded(t *testing.T) {
	launcher, _ := build(t)
	w := startWaiting(t, launcher)
	w.cmd.Process.Kill()
	w.cmd.Wait()
	if e, _ := syscall.WaitForSingleObject(w.helper, 2000); e != syscall.WAIT_TIMEOUT {
		t.Fatal("the helper ended with the launcher")
	}
	if err := os.WriteFile(w.out+".stop", nil, 0o600); err != nil {
		t.Fatal(err)
	}
	if e, _ := syscall.WaitForSingleObject(w.helper, 30000); e != syscall.WAIT_OBJECT_0 {
		t.Fatal("the helper did not finish when it was asked to")
	}
	if _, err := os.Stat(w.out + ".done"); err != nil {
		t.Error("the helper ended without finishing its work")
	}
	if e, _ := syscall.WaitForSingleObject(w.child, 0); e != syscall.WAIT_TIMEOUT {
		t.Error("a program the helper had started ended with the launcher or the helper")
	}
}

const (
	queryLimited  = 0x1000 // PROCESS_QUERY_LIMITED_INFORMATION
	writeDac      = 0x40000
	writeOwner    = 0x80000
	accessDenied  = syscall.Errno(5)
	maximumRights = 0x02000000
)

// The rights a program of the person's must not get on the helper or on anything it starts, each asked for on its own.
var processRights = map[string]uint32{
	"terminate": syscall.PROCESS_TERMINATE, "write memory": 0x20, "operate on memory": 0x8, "create a thread": 0x2, "create a process": 0x80,
	"duplicate a handle": 0x40, "suspend or resume": 0x800, "set information": 0x200, "change the permission list": writeDac, "take ownership": writeOwner,
}

var threadRights = map[string]uint32{"terminate": 0x1, "suspend or resume": 0x2, "set context": 0x10, "resume": 0x1000, "change the permission list": writeDac, "take ownership": writeOwner}

var (
	ntdll          = syscall.NewLazyDLL("ntdll.dll")
	ntQueryObject  = ntdll.NewProc("NtQueryObject")
	ntQueryInfo    = ntdll.NewProc("NtQueryInformationProcess")
	openThread     = kernel32.NewProc("OpenThread")
	thread32First  = kernel32.NewProc("Thread32First")
	thread32Next   = kernel32.NewProc("Thread32Next")
	queryImage     = kernel32.NewProc("QueryFullProcessImageNameW")
	compareObjects = kernelbase.NewProc("CompareObjectHandles")
)

var kernelbase = syscall.NewLazyDLL("kernelbase.dll") // CompareObjectHandles is in kernelbase alone

// The rights to the helper's token a program of the person's must not get: with any of them it could change what the
// helper makes from then on, or copy the token and start a program of its own as administrator.
var tokenRights = map[string]uint32{
	"change the default list": syscall.TOKEN_ADJUST_DEFAULT, "duplicate": syscall.TOKEN_DUPLICATE, "assign as primary": syscall.TOKEN_ASSIGN_PRIMARY,
	"impersonate": syscall.TOKEN_IMPERSONATE, "adjust privileges": syscall.TOKEN_ADJUST_PRIVILEGES, "adjust groups": syscall.TOKEN_ADJUST_GROUPS,
	"adjust the session": syscall.TOKEN_ADJUST_SESSIONID, "change the permission list": writeDac, "take ownership": writeOwner,
}

// hasLogonSID reports whether this sign-in has a logon SID, through which the launcher grants the user's
// programs their rights. A token without one (a service's, maybe a build machine's) gets no entry.
// It reads TokenLogonSid directly, not through the launcher's logonSID, so a logonSID that lost the SID
// cannot turn the rights test into a skip. Only GitHub's machines may lack one; elsewhere that fails.
func hasLogonSID(t *testing.T) bool {
	t.Helper()
	me, _ := syscall.GetCurrentProcess()
	var own syscall.Token
	if err := syscall.OpenProcessToken(me, syscall.TOKEN_QUERY, &own); err != nil {
		t.Fatal(err)
	}
	defer own.Close()
	const tokenLogonSid, errorNotFound = 28, syscall.Errno(1168)
	var want string
	buf := make([]uint64, 128) // TOKEN_GROUPS with one group, aligned for its pointer, which points into it
	var n uint32
	switch err := syscall.GetTokenInformation(own, tokenLogonSid, (*byte)(unsafe.Pointer(&buf[0])), uint32(len(buf)*8), &n); {
	case err == errorNotFound:
	case err != nil:
		t.Fatalf("Windows did not say whether this token has a logon SID: %v", err)
	case *(*uint32)(unsafe.Pointer(&buf[0])) > 0:
		sid := (*syscall.SIDAndAttributes)(unsafe.Add(unsafe.Pointer(&buf[0]), 8)).Sid
		var err error
		if want, err = sid.String(); err != nil {
			t.Fatal(err)
		}
	}
	got, ok := logonSID(own)
	if !ok || got != want {
		t.Fatalf("the launcher's logonSID says %q (%v), Windows says %q", got, ok, want)
	}
	if want == "" && os.Getenv("GITHUB_ACTIONS") != "true" {
		t.Fatal("this sign-in's token has no logon SID: the rights test needs one, and only GitHub's machines may lack it")
	}
	return want != ""
}

// granted is what a handle was given, as Windows recorded it (OBJECT_BASIC_INFORMATION).
func granted(h syscall.Handle) uint32 {
	var info [14]uint32
	if r, _, _ := ntQueryObject.Call(uintptr(h), 0, uintptr(unsafe.Pointer(&info[0])), unsafe.Sizeof(info), 0); r != 0 {
		return 0
	}
	return info[1]
}

// threadsOf lists the ids of a process's threads.
func threadsOf(t *testing.T, pid uint32) []uint32 {
	snap, err := syscall.CreateToolhelp32Snapshot(0x4, 0) // TH32CS_SNAPTHREAD
	if err != nil {
		t.Fatal(err)
	}
	defer syscall.CloseHandle(snap)
	entry := [7]uint32{28} // THREADENTRY32: size, usage, thread, owner, priorities, flags
	var ids []uint32
	for r, _, _ := thread32First.Call(uintptr(snap), uintptr(unsafe.Pointer(&entry[0]))); r != 0; r, _, _ = thread32Next.Call(uintptr(snap), uintptr(unsafe.Pointer(&entry[0]))) {
		if entry[3] == pid {
			ids = append(ids, entry[2])
		}
	}
	return ids
}

// asAPersonsProgram runs check on a thread that acts as an unelevated program of the same person and sign-in:
// this test's own token with Administrators made deny-only and every privilege but the bypass of traverse
// checking taken away. It is that already when the tests run unelevated, as they do here; on GitHub's machines
// they run elevated, and Administrators are given everything on the helper on purpose.
func asAPersonsProgram(t *testing.T, check func()) {
	t.Helper()
	me, _ := syscall.GetCurrentProcess()
	var own syscall.Token
	if err := syscall.OpenProcessToken(me, syscall.TOKEN_DUPLICATE|syscall.TOKEN_QUERY, &own); err != nil {
		t.Fatal(err)
	}
	defer own.Close()
	administrators, err := syscall.StringToSid("S-1-5-32-544")
	if err != nil {
		t.Fatal(err)
	}
	disable := syscall.SIDAndAttributes{Sid: administrators}
	var person syscall.Token
	const disableMaxPrivilege = 0x1
	if r, _, e := advapi32.NewProc("CreateRestrictedToken").Call(uintptr(own), disableMaxPrivilege, 1, uintptr(unsafe.Pointer(&disable)), 0, 0, 0, 0, uintptr(unsafe.Pointer(&person))); r == 0 {
		t.Fatal(e)
	}
	defer person.Close()
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()
	if r, _, e := advapi32.NewProc("ImpersonateLoggedOnUser").Call(uintptr(person)); r == 0 {
		t.Fatal(e)
	}
	defer advapi32.NewProc("RevertToSelf").Call()
	check()
}

// Refusals seen here, as a same-user program, also hold against the real elevated pair, where integrity levels refuse more.
func TestNoOtherProgramOfThePersonCanEndTheHelperOrWhatItStarts(t *testing.T) {
	launcher, folder := build(t)
	logon := hasLogonSID(t)
	w := startWaiting(t, launcher)
	asAPersonsProgram(t, func() {
		for name, pid := range map[string]uint32{"the helper": w.pid, "the helper's child": w.childPid} {
			for right, mask := range processRights {
				if h, err := syscall.OpenProcess(mask, false, pid); err != accessDenied {
					t.Errorf("%s: %q was not refused (%v)", name, right, err)
					if err == nil {
						syscall.CloseHandle(h)
					}
				}
			}
			checked := 0
			for _, id := range threadsOf(t, pid) {
				if h, _, e := openThread.Call(syscall.SYNCHRONIZE, 0, uintptr(id)); h == 0 {
					if e == syscall.Errno(87) {
						continue // the thread ended after the snapshot was taken
					}
					t.Errorf("%s, thread %d: not even a wait is allowed (%v)", name, id, e)
				} else {
					syscall.CloseHandle(syscall.Handle(h))
				}
				checked++
				for right, mask := range threadRights {
					if h, _, e := openThread.Call(uintptr(mask), 0, uintptr(id)); h != 0 || e != accessDenied {
						t.Errorf("%s, thread %d: %q was not refused (%v)", name, id, right, e)
						if h != 0 {
							syscall.CloseHandle(syscall.Handle(h))
						}
					}
				}
			}
			if checked == 0 {
				t.Fatalf("%s: no threads were found, so none were checked", name)
			}
		}
		if !logon {
			// Without a logon SID the user's programs get nothing, so even the app's own check could not open the helper.
			// The rest cannot be checked here, and passing would claim it was. The refusals above were checked.
			t.Skip("this sign-in's token has no logon SID: what a program of the person's may still get cannot be checked")
		}
		// All a user's program may get: on the helper, what the app's check needs; on its child, a wait.
		// READ_CONTROL goes only to the owner via "OW", and the owner is the user only when the launcher runs unelevated, as here.
		for name, want := range map[string]struct {
			pid    uint32
			rights uint32
		}{"the helper": {w.pid, syscall.SYNCHRONIZE | queryLimited}, "the helper's child": {w.childPid, syscall.SYNCHRONIZE}} {
			h, err := syscall.OpenProcess(maximumRights, false, want.pid)
			if err != nil {
				t.Fatalf("%s: %v", name, err)
			}
			if got := granted(h); got&^readControl != want.rights {
				t.Errorf("%s: a program of the person's is given %#x, not %#x", name, got, want.rights)
			}
			syscall.CloseHandle(h)
		}
		// With a handle of query-limited information and synchronise, the app's checks all work.
		helper, err := syscall.OpenProcess(syscall.SYNCHRONIZE|queryLimited, false, w.pid)
		if err != nil {
			t.Fatalf("the helper cannot be looked at as the app looks at it: %v", err)
		}
		defer syscall.CloseHandle(helper)
		buf, n := make([]uint16, 1024), uint32(1024)
		if r, _, e := queryImage.Call(uintptr(helper), 0, uintptr(unsafe.Pointer(&buf[0])), uintptr(unsafe.Pointer(&n))); r == 0 || !strings.EqualFold(syscall.UTF16ToString(buf[:n]), filepath.Join(folder, "T.Elevated.Helper.exe")) {
			t.Errorf("the helper's file: %q (%v)", syscall.UTF16ToString(buf[:n]), e)
		}
		var basic [6]uintptr // PROCESS_BASIC_INFORMATION: exit status, PEB, affinity, priority, id, parent's id
		if r, _, _ := ntQueryInfo.Call(uintptr(helper), 0, uintptr(unsafe.Pointer(&basic[0])), unsafe.Sizeof(basic), 0); r != 0 || basic[4] != uintptr(w.pid) || basic[5] != uintptr(w.cmd.Process.Pid) {
			t.Errorf("the helper's parent: status %#x, id %d, parent %d, not the launcher %d", r, basic[4], basic[5], w.cmd.Process.Pid)
		}
		var created, exited, kernel, user syscall.Filetime
		if err := syscall.GetProcessTimes(helper, &created, &exited, &kernel, &user); err != nil || created.Nanoseconds() == 0 {
			t.Errorf("the helper's start time: %v", err)
		}
		// That handle reaches the helper's token, which must still refuse every right that changes or copies it.
		for right, mask := range tokenRights {
			var token syscall.Token
			if err := syscall.OpenProcessToken(helper, mask, &token); err != accessDenied {
				t.Errorf("the helper's token: %q was not refused (%v)", right, err)
				if err == nil {
					token.Close()
				}
			}
		}
	})
}

// The launcher holds the helper only with query-limited information and synchronise while it waits, and nothing of
// its threads: every handle in the launcher is copied out (the copy keeps its rights) and compared with this test's
// own handles to the helper and to each of its threads (CompareObjectHandles), so a handle to them is found
// whatever rights it has.
func TestTheLauncherKeepsOnlyANarrowHandleToTheHelper(t *testing.T) {
	launcher, _ := build(t)
	w := startWaiting(t, launcher)
	from, err := syscall.OpenProcess(0x40, false, uint32(w.cmd.Process.Pid)) // PROCESS_DUP_HANDLE
	if err != nil {
		t.Fatal(err)
	}
	defer syscall.CloseHandle(from)
	var threads []syscall.Handle
	for _, id := range threadsOf(t, w.pid) {
		if h, _, e := openThread.Call(syscall.SYNCHRONIZE, 0, uintptr(id)); h != 0 {
			threads = append(threads, syscall.Handle(h))
			defer syscall.CloseHandle(syscall.Handle(h))
		} else if e != syscall.Errno(87) { // 87: the thread ended after the snapshot was taken
			t.Fatalf("thread %d of the helper cannot be opened to compare with: %v", id, e)
		}
	}
	if len(threads) == 0 {
		t.Fatal("no thread of the helper was found, so none could be compared")
	}
	same := func(a, b syscall.Handle) bool { r, _, _ := compareObjects.Call(uintptr(a), uintptr(b)); return r != 0 }
	me, _ := syscall.GetCurrentProcess()
	var found []string
	for end := time.Now().Add(5 * time.Second); time.Now().Before(end); time.Sleep(100 * time.Millisecond) {
		found = found[:0]
		for v := uintptr(4); v < 1<<16; v += 4 {
			var h syscall.Handle
			if syscall.DuplicateHandle(from, syscall.Handle(v), me, &h, 0, false, syscall.DUPLICATE_SAME_ACCESS) != nil {
				continue
			}
			if same(h, w.helper) {
				found = append(found, "process "+strconv.FormatUint(uint64(granted(h)), 16))
			}
			for _, th := range threads {
				if same(h, th) {
					found = append(found, "thread "+strconv.FormatUint(uint64(granted(h)), 16))
				}
			}
			syscall.CloseHandle(h)
		}
		if reflect.DeepEqual(found, []string{"process 101000"}) {
			return
		}
	}
	t.Errorf("the launcher holds %q of the helper, not one process handle with 101000", found)
}

// A launcher that Windows will not let set the permission list ends with 3 and starts nothing. It is
// started suspended, on the copy of this test's own token Windows gives it, and before it runs, that
// token's own list is made to refuse the right to change the default list (and, through "OW", its
// owner the right to change that list back). The same with the right left in starts the helper, so
// what refused it is the missing right alone.
func TestALauncherThatCannotProtectTheHelperStartsNothing(t *testing.T) {
	launcher, _ := build(t)
	me, _ := syscall.GetCurrentProcess()
	var own syscall.Token
	if err := syscall.OpenProcessToken(me, syscall.TOKEN_QUERY, &own); err != nil {
		t.Fatal(err)
	}
	user, err := own.GetTokenUser()
	own.Close()
	if err != nil {
		t.Fatal(err)
	}
	sid, err := user.User.Sid.String()
	if err != nil {
		t.Fatal(err)
	}
	for _, c := range []struct {
		rights string
		code   int
	}{{`0x3017f`, 3}, {`0x301ff`, 37}} { // every right on a token but WRITE_DAC and WRITE_OWNER, and but TOKEN_ADJUST_DEFAULT (0x80) in the first
		out := filepath.Join(t.TempDir(), "got.txt")
		if code := startOnAToken(t, launcher, out, `D:(A;;GA;;;SY)(A;;`+c.rights+`;;;`+sid+`)(A;;0x20000;;;OW)`); code != c.code {
			t.Errorf("%s: exit code %d, not %d", c.rights, code, c.code)
		}
		if _, err := os.Stat(out); (err == nil) != (c.code == 37) {
			t.Errorf("%s: a helper was started: %v", c.rights, err == nil)
		}
	}
}

// startOnAToken starts the launcher suspended, gives its token the permission list, lets it run and returns its exit code.
func startOnAToken(t *testing.T, launcher, out, list string) int {
	t.Helper()
	cmd := exec.Command(launcher, "--pipe", out)
	cmd.SysProcAttr = &syscall.SysProcAttr{CreationFlags: 0x4} // CREATE_SUSPENDED
	if err := cmd.Start(); err != nil {
		t.Fatal(err)
	}
	defer func() { cmd.Process.Kill(); cmd.Wait() }()
	pid := uint32(cmd.Process.Pid)
	p, err := syscall.OpenProcess(queryLimited, false, pid)
	if err != nil {
		t.Fatal(err)
	}
	defer syscall.CloseHandle(p)
	var token syscall.Token
	if err := syscall.OpenProcessToken(p, readControl|writeDac, &token); err != nil {
		t.Fatal(err)
	}
	defer token.Close()
	sd, ok := descriptor(list)
	if !ok {
		t.Fatal("no descriptor")
	}
	if r, _, e := advapi32.NewProc("SetKernelObjectSecurity").Call(uintptr(token), 4, sd); r == 0 { // DACL_SECURITY_INFORMATION
		t.Fatal(e)
	}
	threads := threadsOf(t, pid)
	if len(threads) != 1 {
		t.Fatalf("%d threads in a suspended launcher", len(threads))
	}
	th, _, e := openThread.Call(0x2, 0, uintptr(threads[0])) // THREAD_SUSPEND_RESUME
	if th == 0 {
		t.Fatal(e)
	}
	defer syscall.CloseHandle(syscall.Handle(th))
	if r, _, e := kernel32.NewProc("ResumeThread").Call(th); r == ^uintptr(0) {
		t.Fatal(e)
	}
	return exitCode(cmd.Wait())
}

// removeAllRetrying removes dir, retrying for up to d while a file in it is still held.
// waitForProgramsOf (below) waits for every process running exactly file (the stand-in helper and its "sleep" copy)
// to end so its folder can be deleted. It kills those it may; a protected one it can only wait for,
// once the caller has asked it to end.
func removeAllRetrying(dir string, d time.Duration) {
	for end := time.Now().Add(d); ; time.Sleep(200 * time.Millisecond) {
		if err := os.RemoveAll(dir); err == nil || time.Now().After(end) {
			return
		}
	}
}

func waitForProgramsOf(file string) {
	snap, err := syscall.CreateToolhelp32Snapshot(syscall.TH32CS_SNAPPROCESS, 0)
	if err != nil {
		return
	}
	defer syscall.CloseHandle(snap)
	entry := syscall.ProcessEntry32{}
	entry.Size = uint32(unsafe.Sizeof(entry))
	for err = syscall.Process32First(snap, &entry); err == nil; err = syscall.Process32Next(snap, &entry) {
		h, e := syscall.OpenProcess(syscall.SYNCHRONIZE|syscall.PROCESS_TERMINATE|queryLimited, false, entry.ProcessID)
		if e != nil {
			if h, e = syscall.OpenProcess(syscall.SYNCHRONIZE|queryLimited, false, entry.ProcessID); e != nil {
				continue
			}
		}
		buf, n := make([]uint16, 1024), uint32(1024)
		if r, _, _ := queryImage.Call(uintptr(h), 0, uintptr(unsafe.Pointer(&buf[0])), uintptr(unsafe.Pointer(&n))); r != 0 && strings.EqualFold(syscall.UTF16ToString(buf[:n]), file) {
			syscall.TerminateProcess(h, 1)
			syscall.WaitForSingleObject(h, 30000)
		}
		syscall.CloseHandle(h)
	}
}

// The launcher is killed at every point of its start. A started helper must still finish (it writes its input
// 200 ms after starting), and none may remain, running or suspended, 10 s later: Windows will not open a running
// program's file for writing. Kills are spread over one full run, timed first so a slow machine gets a long
// enough window. The test fails if no helper was seen starting, since then it checked nothing.
func TestNoHelperIsLeftWheneverTheLauncherIsEnded(t *testing.T) {
	launcher, folder := build(t)
	helper := filepath.Join(folder, "T.Elevated.Helper.exe")
	t.Cleanup(func() { waitForProgramsOf(helper) }) // runs on failure too, before the test's folder is deleted
	run := func(out string) *exec.Cmd { return exec.Command(launcher, "--pipe", out, "pause") }
	run(filepath.Join(t.TempDir(), "warm.txt")).Run()
	began := time.Now()
	run(filepath.Join(t.TempDir(), "timed.txt")).Run()
	whole := max(time.Since(began), 5*time.Millisecond)
	const runs = 150
	seen, partWay := 0, 0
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
		_, begun := os.Stat(out + ".began")
		if _, done := os.Stat(out); begun == nil && done != nil {
			partWay++ // ended part-way: the helper had begun its own code and not yet finished when its launcher was ended
		}
		gone := false
		for end := time.Now().Add(10 * time.Second); !gone && time.Now().Before(end); time.Sleep(5 * time.Millisecond) {
			f, err := os.OpenFile(helper, os.O_WRONLY, 0)
			if gone = err == nil; gone {
				f.Close()
			}
		}
		if !gone {
			t.Fatalf("run %d: a helper is left 10 s after its launcher was ended", i)
		}
		// A helper Windows made but whose own code never ran (its launcher ended inside CreateProcessW) has done nothing; one whose code ran must finish.
		if _, begun := os.Stat(out + ".began"); begun == nil {
			seen++
			if _, err := os.Stat(out); err != nil {
				t.Fatalf("run %d: a helper that was started did not finish after its launcher was ended", i)
			}
		}
	}
	t.Logf("a helper was seen started in %d of %d runs, %d of them ended part-way; one whole run takes %v", seen, runs, partWay, whole)
	if seen == 0 || partWay == 0 {
		t.Fatalf("no helper was seen started (%d) or ended part-way (%d) in %d runs (one whole run takes %v): nothing was checked", seen, partWay, runs, whole)
	}
}

// Started by its 8.3 short path, it still starts its own helper (and, elevated, its folder still passes).
func TestAShortPathStartsTheSameHelper(t *testing.T) {
	launcher, _ := build(t)
	short := pathCall(t, getShortPathName, launcher)
	if short == launcher {
		t.Skip("this drive makes no short names")
	}
	out := filepath.Join(t.TempDir(), "what it got.txt")
	if err := exec.Command(short, "--pipe", out).Run(); err == nil {
		t.Fatalf("%s: ended with 0", short)
	} else if e, ok := err.(*exec.ExitError); !ok || e.ExitCode() != 37 {
		t.Fatalf("%s: %v", short, err)
	}
}

func TestAHelperThatCannotBeStartedIsNotTheHelpersOwnRefusal(t *testing.T) {
	launcher, folder := build(t)
	helper := filepath.Join(folder, "T.Elevated.Helper.exe")
	if err := os.WriteFile(helper, []byte("not a program"), 0o600); err != nil {
		t.Fatal(err)
	}
	if code := exitCode(exec.Command(launcher, "--pipe").Run()); code != 3 {
		t.Errorf("a file that is not a program: exit code %d", code)
	}
	if err := os.Remove(helper); err != nil {
		t.Fatal(err)
	}
	if code := exitCode(exec.Command(launcher, "--pipe").Run()); code != 3 {
		t.Errorf("no helper: exit code %d", code)
	}
}

func TestAFileInUseStartsNothingButARemoval(t *testing.T) {
	launcher, folder := build(t)
	beside := filepath.Join(folder, "lib.dll")
	if err := os.WriteFile(beside, []byte("x"), 0o600); err != nil {
		t.Fatal(err)
	}
	adminOnly(t, folder)
	letGo := holdLock(t, beside)
	out := filepath.Join(t.TempDir(), "got.txt")
	if code := exitCode(exec.Command(launcher, "--pipe", out).Run()); code != 5 {
		t.Errorf("in use: exit code %d", code)
	}
	if _, err := os.Stat(out); err == nil {
		t.Error("in use: the helper ran")
	}
	if code := exitCode(exec.Command(launcher, "--remove-for-uninstall").Run()); code != 37 {
		t.Errorf("a removal: exit code %d", code)
	}
	letGo()
	if code := exitCode(exec.Command(launcher, "--pipe", out).Run()); code != 37 {
		t.Errorf("let go of: exit code %d", code)
	}
}

func TestOnlyTheHelpersOwnFirstWordsStartIt(t *testing.T) {
	for in, want := range map[string]bool{
		` --pipe a --op b`: true, ` --remove-for-uninstall`: true, `	 --pipe`: true, ` --pipe`: true, ` --remove-for-uninstall extra`: true,
		` --ready-for-install`: true, ` --ready-for-install S-1-5-21-1-2-3-1001`: true, ` --ready-for-install `: true,
		``: false, ` `: false, ` --depsfile C:\x\a.deps.json --pipe a`: false, ` --runtimeconfig x --pipe a`: false, ` --additionalprobingpath C:\x --pipe a`: false,
		` "--pipe" a`: false, ` --pipe"" a`: false, ` --pipes a`: false, ` --PIPE a`: false, ` -pipe a`: false, ` x --pipe a`: false, ` --remove-for-uninstall2`: false,
		` --ready-for-installs`: false, ` --READY-FOR-INSTALL`: false, ` "--ready-for-install"`: false, ` S-1-5-18 --ready-for-install`: false, ` --ready`: false,
	} {
		if got := helperWords(wide(in)); got != want {
			t.Errorf("%q: %v, want %v", in, got, want)
		}
	}
}

// The .NET host reads --depsfile, --runtimeconfig and the like from the front of the helper's line: a line that does not start with the helper's own words starts nothing.
func TestALineWithoutTheHelpersFirstWordStartsNothing(t *testing.T) {
	launcher, _ := build(t)
	for _, args := range [][]string{
		{},
		{"--depsfile", `C:\x\a.deps.json`, "--pipe", "a", "--op", "b"},
		{"--runtimeconfig", `C:\x\a.runtimeconfig.json`, "--pipe", "a"},
		{"--additionalprobingpath", `C:\x`, "--pipe", "a"},
		{"x", "--pipe", "a"},
	} {
		out := filepath.Join(t.TempDir(), "got.txt")
		if code := exitCode(exec.Command(launcher, append(args, out)...).Run()); code != 3 {
			t.Errorf("%q: exit code %d", args, code)
		}
		if _, err := os.Stat(out); err == nil {
			t.Errorf("%q: the helper ran", args)
		}
	}
}

// Started as the launcher (TestLibrariesComeFromSystem32AloneOnceItRuns), this test program
// does what the launcher does, and ends with what happened to a library beside it.
func TestMain(m *testing.M) {
	if len(os.Args) == 4 && os.Args[3] == "as-the-launcher" {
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
	adminOnly(t, folder)
	if code := exitCode(exec.Command(launcher, "--pipe", filepath.Join(t.TempDir(), "got.txt"), "as-the-launcher").Run()); code != 73 {
		t.Errorf("exit code %d (70: no library beside a program is ever loaded, 71: the helper did not run, 72: one was loaded after the launcher's start)", code)
	}
}
