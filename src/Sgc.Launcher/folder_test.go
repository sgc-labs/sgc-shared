// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"syscall"
	"testing"
	"time"
	"unsafe"
)

var (
	getSecurityDescriptorOwner = advapi32.NewProc("GetSecurityDescriptorOwner")
	setNamedSecurityInfo       = advapi32.NewProc("SetNamedSecurityInfoW")
	getShortPathName           = kernel32.NewProc("GetShortPathNameW")
)

func trustAll(string) bool { return true }

// parts reads the owner and permission list out of a descriptor made from SDDL (LocalAlloc memory, freed when the test ends).
func parts(t *testing.T, sddl string) (owner, dacl unsafe.Pointer) {
	t.Helper()
	sd, ok := descriptor(sddl)
	if !ok {
		t.Fatalf("%s: not a descriptor", sddl)
	}
	t.Cleanup(func() { syscall.LocalFree(syscall.Handle(sd)) })
	var present, defaulted int32
	if r, _, e := getSecurityDescriptorOwner.Call(sd, uintptr(unsafe.Pointer(&owner)), uintptr(unsafe.Pointer(&defaulted))); r == 0 {
		t.Fatal(e)
	}
	if r, _, e := getSecurityDescriptorD.Call(sd, uintptr(unsafe.Pointer(&present)), uintptr(unsafe.Pointer(&dacl)), uintptr(unsafe.Pointer(&defaulted))); r == 0 {
		t.Fatal(e)
	}
	if present == 0 {
		dacl = nil // GetSecurityInfo gives no list then too
	}
	return owner, dacl
}

const sidTI = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"

// The rule is AdminOnly.CheckDescriptor's (tests/Sgc.Core.Tests/AdminOnlyTests.cs has the same cases), with two
// differences on purpose: an entry of a kind files never carry, such as an object entry, is refused, and a drive's root is judged
// as any folder above, its delete right included, as AdminOnly.CheckInstall does for a program that is run elevated.
func TestThePermissionRuleIsAdminOnlys(t *testing.T) {
	for _, c := range []struct{ sddl, strict, parent string }{
		{"O:BAD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)", "", ""},
		{"O:" + sidTI + "D:(A;;FA;;;" + sidTI + ")(A;;FA;;;SY)(A;;FR;;;BU)(A;;0x1200a9;;;S-1-15-2-1)", "", ""},
		{"O:SYD:", "", ""}, // an empty list lets no one in
		{"O:BUD:(A;;FA;;;BA)", "is owned by S-1-5-32-545", "is owned by S-1-5-32-545"},
		{"O:BA", "has no permissions list", "has no permissions list"},
		{"O:BAD:NO_ACCESS_CONTROL", "has no permissions list", "has no permissions list"},
		{"O:BAD:(A;;FA;;;BU)", "can be changed by S-1-5-32-545", "can be changed by S-1-5-32-545"},
		{"O:BAD:(A;;GA;;;WD)", "can be changed by S-1-1-0", "can be changed by S-1-1-0"},
		{"O:BAD:(A;;0x02000000;;;AU)", "can be changed by S-1-5-11", "can be changed by S-1-5-11"},
		{"O:BAD:(A;;FA;;;OW)", "can be changed by S-1-3-4", "can be changed by S-1-3-4"},
		{"O:BAD:(A;;0x40;;;BU)", "can be changed by S-1-5-32-545", "can be changed by S-1-5-32-545"},                      // delete what is inside
		{"O:BAD:(A;;0x10000;;;BU)", "can be changed by S-1-5-32-545", "can be changed by S-1-5-32-545"},                   // delete
		{"O:BAD:(A;;0xc0000;;;BU)", "can be changed by S-1-5-32-545", "can be changed by S-1-5-32-545"},                   // permissions, owner
		{"O:BAD:(A;;0x116;;;BU)", "can be changed by S-1-5-32-545", ""},                                                   // add, write: as every user may in a drive's root
		{"O:BAD:(A;;GW;;;BU)", "can be changed by S-1-5-32-545", ""},                                                      // generic write
		{"O:BAD:(A;;FR;;;BU)(A;;FX;;;WD)", "", ""},                                                                        // read and run
		{"O:BAD:(A;OICIIO;FA;;;CO)", "", ""},                                                                              // each new item's maker
		{"O:BAD:(A;OICIIO;FA;;;BU)", "can be changed by S-1-5-32-545", ""},                                                // only what is made inside
		{"O:BAD:(D;;FA;;;BU)(A;;FA;;;BA)", "", ""},                                                                        // denying is skipped
		{"O:BAD:(XA;;FA;;;BU;(Member_of {SID(BA)}))", "can be changed by S-1-5-32-545", "can be changed by S-1-5-32-545"}, // a condition is not trusted
		{"O:BAD:(OA;;FR;bf967aba-0de6-11d0-a285-00aa003049e2;;BU)", "cannot be checked", "cannot be checked"},             // an object entry

		// the root of a drive Windows formatted (AdminOnlyTests has the same list)
		{"O:SYG:SYD:(A;OICIIO;SDGXGWGR;;;AU)(A;;0x1301bf;;;AU)(A;;FA;;;SY)(A;OICIIO;GA;;;SY)(A;OICIIO;GA;;;BA)(A;;FA;;;BA)(A;;0x1200a9;;;BU)(A;OICIIO;GXGR;;;BU)", "can be changed by S-1-5-11", "can be changed by S-1-5-11"},
	} {
		owner, dacl := parts(t, c.sddl)
		for _, p := range []struct {
			parent bool
			want   string
		}{{false, c.strict}, {true, c.parent}} {
			got := judge("x", owner, dacl, p.parent, trustedSID)
			if (p.want == "") != (got == "") || !strings.Contains(got, p.want) {
				t.Errorf("%s (parent %v): %q, want %q", c.sddl, p.parent, got, p.want)
			}
		}
	}
}

// Every length in a list is checked against the list's own size before anything after it is read.
func TestAListThatDoesNotAddUpCannotBeChecked(t *testing.T) {
	ba := []byte{1, 2, 0, 0, 0, 0, 0, 5, 32, 0, 0, 0, 0x20, 2, 0, 0} // S-1-5-32-544
	bu := []byte{1, 2, 0, 0, 0, 0, 0, 5, 32, 0, 0, 0, 0x21, 2, 0, 0} // S-1-5-32-545
	ace := func(kind byte, size int, mask uint32, sid []byte) []byte {
		b := []byte{kind, 0, byte(size), byte(size >> 8), byte(mask), byte(mask >> 8), byte(mask >> 16), byte(mask >> 24)}
		return append(b, sid...)
	}
	list := func(count int, aces ...[]byte) unsafe.Pointer {
		b := []byte{2, 0, 0, 0, byte(count), byte(count >> 8), 0, 0}
		for _, a := range aces {
			b = append(b, a...)
		}
		b[2], b[3] = byte(len(b)), byte(len(b)>>8)
		return unsafe.Pointer(&b[0])
	}
	owner := unsafe.Add(list(0, ba), 8) // a SID, behind a header that is not read
	for name, c := range map[string]struct {
		dacl unsafe.Pointer
		want string
	}{
		"well made":                   {list(1, ace(0, 24, 0x1f01ff, bu)), "can be changed by S-1-5-32-545"},
		"well made, read only":        {list(1, ace(0, 24, 0x1200a9, bu)), ""},
		"an entry of size 0":          {list(1, ace(0, 0, 0x1f01ff, bu)), "cannot be checked"},
		"an entry past the list":      {list(1, ace(0, 28, 0x1f01ff, bu)), "cannot be checked"},
		"more entries than there are": {list(2, ace(0, 24, 0x1200a9, bu)), "cannot be checked"},
		"a SID past its entry":        {list(1, ace(0, 20, 0x1f01ff, bu[:12])), "cannot be checked"},
		"a SID that is not one":       {list(1, ace(0, 24, 0x1f01ff, append([]byte{9}, bu[1:]...))), "cannot be checked"},
		"an unknown kind":             {list(1, ace(0x11, 24, 0x1, bu)), "cannot be checked"},
	} {
		if got := judge("x", owner, c.dacl, false, trustedSID); (c.want == "") != (got == "") || !strings.Contains(got, c.want) {
			t.Errorf("%s: %q, want %q", name, got, c.want)
		}
	}
	if got := judge("x", nil, list(0), false, trustedSID); !strings.Contains(got, "has no owner") {
		t.Error(got)
	}
}

func TestOnlyHighIntegrityAndAboveIsElevated(t *testing.T) {
	for label, want := range map[string]bool{
		"S-1-16-12288": true, "S-1-16-16384": true, "S-1-16-20480": true, "S-1-16-8192": false, "S-1-16-8448": false, "S-1-16-4096": false, "S-1-16-0": false,
		"S-1-16-": true, "S-1-16-12x": true, "S-1-16-99999999999": true, "S-1-5-18": true, "": true, // what cannot be read leads to the check
	} {
		if got := atLeastHigh(label); got != want {
			t.Errorf("%q: %v, want %v", label, got, want)
		}
	}
}

func TestElevatedIsWhatWindowsSays(t *testing.T) {
	out, err := exec.Command(filepath.Join(pathFrom(getSystemDirectory, false), "whoami.exe"), "/groups").Output()
	if err != nil {
		t.Fatal(err)
	}
	high := strings.Contains(string(out), "S-1-16-12288") || strings.Contains(string(out), "S-1-16-16384")
	if elevated() != high {
		t.Errorf("elevated() is %v, whoami says high integrity %v", elevated(), high)
	}
}

func TestWindowsOwnFolderPassesAndAFolderOfTheUsersDoesNot(t *testing.T) {
	if got := checkInstall(filepath.Join(pathFrom(getSystemDirectory, false), "drivers", "etc"), trustedSID); got != "" {
		t.Error(got)
	}
	if got := checkInstall(longPath(t, t.TempDir()), trustedSID); got == "" {
		t.Error("a folder in the user's own profile passed")
	}
}

// longPath gives the folder's full long name: GitHub's machines name the temporary folder with a short 8.3 name.
func longPath(t *testing.T, p string) string {
	t.Helper()
	return pathCall(t, getLongPathName, p)
}

func pathCall(t *testing.T, proc *syscall.LazyProc, p string) string {
	t.Helper()
	in, _ := syscall.UTF16PtrFromString(p)
	buf := make([]uint16, longestPath)
	n, _, e := proc.Call(uintptr(unsafe.Pointer(in)), uintptr(unsafe.Pointer(&buf[0])), uintptr(len(buf)))
	if n == 0 || n >= uintptr(len(buf)) {
		t.Fatalf("%s: %v", p, e)
	}
	return syscall.UTF16ToString(buf[:n])
}

// What the walk refuses, with the owner rule set aside (trustAll), so it runs in a folder of the user's own.
func TestTheWalkRefusesLinksOtherNamesAndDepth(t *testing.T) {
	root := filepath.Join(longPath(t, t.TempDir()), "in stall")
	write := func(name string) string {
		p := filepath.Join(root, name)
		if err := os.MkdirAll(filepath.Dir(p), 0o700); err != nil {
			t.Fatal(err)
		}
		if err := os.WriteFile(p, []byte("x"), 0o600); err != nil {
			t.Fatal(err)
		}
		return p
	}
	write("a.dll")
	write(`runtimes\win-x64\native\b.dll`)
	for _, p := range []string{root, strings.ToUpper(root), root + `\runtimes`} {
		if got := checkInstall(p, trustAll); got != "" {
			t.Errorf("%s: %s", p, got)
		}
	}
	for p, want := range map[string]string{root + `\`: "not a full path", `runtimes\x`: "not a full path", `\\?\` + root: "not a full path", `\\server\share\x`: "not a full path"} {
		if got := checkInstall(p, trustAll); !strings.Contains(got, want) {
			t.Errorf("%s: %q, want %q", p, got, want)
		}
	}
	if short := pathCall(t, getShortPathName, root); short != root { // only where the drive makes short names
		if got := checkInstall(short, trustAll); !strings.Contains(got, "leads somewhere else") {
			t.Errorf("%s: %q", short, got)
		}
	}

	other := write("c.dll")
	if err := os.Link(other, filepath.Join(root, "c2.dll")); err != nil {
		t.Fatal(err)
	}
	if got := checkInstall(root, trustAll); !strings.Contains(got, "has another name") {
		t.Errorf("a hard link: %q", got)
	}
	os.Remove(filepath.Join(root, "c2.dll"))

	cmd := filepath.Join(pathFrom(getSystemDirectory, false), "cmd.exe")
	if out, err := exec.Command(cmd, "/d", "/c", "mklink", "/j", filepath.Join(root, "runtimes", "j"), pathFrom(getSystemDirectory, false)).CombinedOutput(); err != nil {
		t.Fatalf("%v %s", err, out)
	}
	if got := checkInstall(root, trustAll); !strings.Contains(got, `runtimes\j is a link`) {
		t.Errorf("a junction: %q", got)
	}
	if got := checkInstall(filepath.Join(root, "runtimes", "j"), trustAll); !strings.Contains(got, "is a link") {
		t.Errorf("a junction as the folder: %q", got)
	}
	os.Remove(filepath.Join(root, "runtimes", "j"))

	deep := root
	for i := 0; i < treeMostDepth; i++ {
		deep = filepath.Join(deep, "d")
	}
	write(deep[len(root)+1:] + `\x.dll`)
	if got := checkInstall(root, trustAll); !strings.Contains(got, "is too deep") {
		t.Errorf("deep: %q", got)
	}
	if got := checkInstall(filepath.Join(root, "d"), trustAll); got != "" {
		t.Errorf("one less deep: %q", got)
	}
}

// holdLock holds a lock on the file until letGo or the test's end.
func holdLock(t *testing.T, path string) (letGo func()) {
	t.Helper()
	const overlapped, requestBatchOplock = 0x40000000, 0x00090008
	name, err := syscall.UTF16PtrFromString(path)
	if err != nil {
		t.Fatal(err)
	}
	h, err := syscall.CreateFile(name, readControl|fileReadAttributes|synchronizeRight, shareAll, nil, syscall.OPEN_EXISTING, overlapped, 0)
	if err != nil {
		t.Fatal(err)
	}
	over := new(syscall.Overlapped)
	if r, _, e := kernel32.NewProc("DeviceIoControl").Call(uintptr(h), requestBatchOplock, 0, 0, 0, 0, 0, uintptr(unsafe.Pointer(over))); r != 0 || e != syscall.ERROR_IO_PENDING {
		t.Fatalf("no lock on %s: %v", path, e)
	}
	closed := false
	letGo = func() {
		if !closed {
			closed = true
			syscall.CloseHandle(h)
			runtime.KeepAlive(over)
		}
	}
	t.Cleanup(letGo)
	return letGo
}

func TestAHeldFileHoldsNothingUp(t *testing.T) {
	root := longPath(t, t.TempDir())
	held := filepath.Join(root, "held.dll")
	if err := os.WriteFile(held, []byte("x"), 0o600); err != nil {
		t.Fatal(err)
	}
	letGo := holdLock(t, held)
	done := make(chan string, 1)
	go func() { done <- checkInstall(root, trustAll) }()
	select {
	case got := <-done:
		if got != "" {
			t.Error(got)
		}
	case <-time.After(10 * time.Second):
		t.Fatal("the check waits for the holder")
	}
	if got := checkOne(held, false, false, func(string) bool { return false }); got == "" {
		t.Error("a held file passes with nobody trusted")
	}
	if !inUse(root) {
		t.Error("held.dll is in use")
	}
	letGo()
	if inUse(root) {
		t.Error("held.dll was let go of")
	}
}

func TestANameThatWindowsWouldTrimIsRefused(t *testing.T) {
	for _, p := range []string{`C:\apps.`, `C:\apps `, `C:\apps.\in`} {
		if got := checkInstall(p, trustAll); !strings.Contains(got, "leads somewhere else") {
			t.Errorf("%q: %q", p, got)
		}
	}
}

// A folder's list takes several reads; every name comes back once, as it is.
func TestEveryEntryIsListed(t *testing.T) {
	root := longPath(t, t.TempDir())
	want := map[string]bool{}
	for i := 0; i < 400; i++ {
		name := fmt.Sprintf("%03d %s.dll", i, strings.Repeat("é", 90))
		want[name] = true
		if err := os.WriteFile(filepath.Join(root, name), nil, 0o600); err != nil {
			t.Fatal(err)
		}
	}
	h, reason := open(root, true)
	if reason != "" {
		t.Fatal(reason)
	}
	defer syscall.CloseHandle(h)
	got, ok := list(h)
	if !ok || len(got) != len(want) {
		t.Fatalf("%v, %d entries", ok, len(got))
	}
	for _, e := range got {
		if !want[e.name] || e.attributes&attributeDirectory != 0 {
			t.Errorf("%q", e.name)
		}
		delete(want, e.name)
	}
}

func TestOnlyAFixedDrivePasses(t *testing.T) {
	for l := 'Z'; l >= 'D'; l-- {
		root, _ := syscall.UTF16PtrFromString(string(l) + `:\`)
		if r, _, _ := getDriveType.Call(uintptr(unsafe.Pointer(root))); r == 1 { // DRIVE_NO_ROOT_DIR: no such drive
			if got := checkInstall(string(l)+`:\x\y`, trustAll); !strings.Contains(got, "is not a fixed drive") {
				t.Error(got)
			}
			return
		}
	}
	t.Skip("every drive letter is taken")
}

const (
	adminOnlySDDL       = "O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)"
	unprotectedDaclInfo = 0x20000000 // UNPROTECTED_DACL_SECURITY_INFORMATION: entries come from the folder above again
)

// adminOnlyDir makes a folder in parent, ProgramData if it is empty, that only administrators and the system can change.
func adminOnlyDir(t *testing.T, parent string) string {
	t.Helper()
	if parent == "" {
		parent = os.Getenv("ProgramData")
		if len(parent) < 4 || parent[1] != ':' {
			t.Fatalf("ProgramData is %q", parent)
		}
	}
	sd, ok := descriptor(adminOnlySDDL)
	if !ok {
		t.Fatal("no descriptor")
	}
	defer syscall.LocalFree(syscall.Handle(sd))
	dir := filepath.Join(parent, fmt.Sprintf("sgc-launcher-test-%d-%d", os.Getpid(), time.Now().UnixNano()))
	p, _ := syscall.UTF16PtrFromString(dir)
	if err := syscall.CreateDirectory(p, &syscall.SecurityAttributes{Length: uint32(unsafe.Sizeof(syscall.SecurityAttributes{})), SecurityDescriptor: sd}); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { removeAllRetrying(dir, 15*time.Second) })
	return dir
}

// adminOnly gives everything in folder, the folder too, to Administrators, with only the entries it takes from above.
// Go builds a program elsewhere and moves it in, and a moved file keeps the permissions it was made with.
// Unelevated it does nothing: the launcher checks no folder then.
func adminOnly(t *testing.T, folder string) {
	t.Helper()
	if !elevated() {
		return
	}
	ba, err := syscall.StringToSid(sidAdministrators)
	if err != nil {
		t.Fatal(err)
	}
	empty := [2]uint32{2 | 8<<16, 0} // ACL_REVISION, a size of 8 and no entries
	err = filepath.WalkDir(folder, func(path string, _ os.DirEntry, err error) error {
		if err != nil {
			return err
		}
		return setSecurity(path, ownerInfo|daclInfo|unprotectedDaclInfo, unsafe.Pointer(ba), unsafe.Pointer(&empty[0]))
	})
	if err != nil {
		t.Fatal(err)
	}
}

func setSecurity(path string, what uintptr, owner, dacl unsafe.Pointer) error {
	p, _ := syscall.UTF16PtrFromString(path)
	if r, _, _ := setNamedSecurityInfo.Call(uintptr(unsafe.Pointer(p)), seFileObject, what, uintptr(owner), 0, uintptr(dacl), 0); r != 0 {
		return fmt.Errorf("%s: %w", path, syscall.Errno(r))
	}
	return nil
}

// allow gives path these entries of its own, in SDDL, beside those it takes from the folder above.
func allow(t *testing.T, path, entries string) {
	t.Helper()
	_, dacl := parts(t, "O:BAD:"+entries)
	if err := setSecurity(path, daclInfo|unprotectedDaclInfo, nil, dacl); err != nil {
		t.Fatal(err)
	}
}

// Elevated, the launcher starts nothing from a folder anyone but administrators could change, or from under one.
// Before the check, each of these started the helper, which exits 37.
func TestAFolderOthersCanChangeStartsNothing(t *testing.T) {
	if !elevated() {
		if os.Getenv("GITHUB_ACTIONS") == "true" {
			t.Fatal("GitHub's machines run these tests elevated; here they are not, so this test would prove nothing")
		}
		t.Skip("only an elevated launcher checks its folder; GitHub's machines run these tests elevated")
	}
	starts := func(launcher string) (int, bool) {
		out := filepath.Join(t.TempDir(), "got.txt")
		code := exitCode(exec.Command(launcher, "--pipe", out).Run())
		_, err := os.Stat(out)
		return code, err == nil
	}
	launcher, folder := build(t)
	if code, ran := starts(launcher); code != 37 || !ran {
		t.Fatalf("an admin-only folder: exit code %d, helper ran %v", code, ran)
	}
	copyTo := func(to string) string {
		for _, name := range []string{"T.Elevated.exe", "T.Elevated.Helper.exe"} {
			b, err := os.ReadFile(filepath.Join(folder, name))
			if err == nil {
				err = os.WriteFile(filepath.Join(to, name), b, 0o600)
			}
			if err != nil {
				t.Fatal(err)
			}
		}
		adminOnly(t, to)
		return filepath.Join(to, "T.Elevated.exe")
	}
	refused := func(what, launcher string) {
		t.Helper()
		if code, ran := starts(launcher); code != 3 || ran {
			t.Errorf("%s: exit code %d, helper ran %v", what, code, ran)
		}
	}

	mine := filepath.Join(t.TempDir(), "in stall")
	if err := os.Mkdir(mine, 0o700); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { removeAllRetrying(mine, 15*time.Second) })
	refused("an admin-only folder in one of the user's own", copyTo(adminOnlyDir(t, mine)))
	other := copyTo(adminOnlyDir(t, ""))
	allow(t, filepath.Dir(other), "(A;;FA;;;BU)")
	refused("a folder every user may change", other)

	allow(t, filepath.Join(folder, "T.Elevated.Helper.exe"), "(A;;0x116;;;BU)")
	refused("a helper every user may write", launcher)
	adminOnly(t, folder)
	allow(t, folder, "(A;OICIIO;FA;;;BU)")
	refused("a folder whose new items every user may change", launcher)
	adminOnly(t, folder)
	if err := os.WriteFile(filepath.Join(folder, "hostfxr.dll"), nil, 0o600); err != nil {
		t.Fatal(err)
	}
	adminOnly(t, folder)
	allow(t, filepath.Join(folder, "hostfxr.dll"), "(A;;FA;;;AU)")
	refused("a library beside it every user may change", launcher)
	adminOnly(t, folder)
	if code, ran := starts(launcher); code != 37 || !ran {
		t.Errorf("admin-only again: exit code %d, helper ran %v", code, ran)
	}
}
