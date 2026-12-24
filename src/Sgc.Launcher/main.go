// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// The elevated launcher (docs/elevated-helper.md "The launcher"). An app starts
// this program with Windows' administrator prompt, under the helper's name
// (X.Elevated.exe). It starts the app's managed helper, X.Elevated.Helper.exe beside it,
// with the same arguments and a small environment of its own, waits, and ends with the
// helper's exit code. It exists because Windows gives an elevated program the user's own
// environment variables (HKCU\Environment), and .NET loads code and writes files they name
// before any of the helper's own code runs.
//
// It reads only the file of the helper it starts and, elevated, the permissions of its own
// folder, what is in it and the folders above it (folder.go): not the environment, the
// current folder or the PATH. The only packages are syscall and unsafe. Go's runtime itself reads
// GODEBUG, GOGC, GOMEMLIMIT, GOMAXPROCS and GOTRACEBACK: none of them names a file or a
// library, so they can only slow or stop this program. Go loads Windows' libraries from
// System32 alone.
//
// Before it starts anything it sets its token's default DACL
// (protect): the helper, its threads and every program the helper starts are then out of
// reach of the user's own programs, which could otherwise end them part-way, or end an
// sc.exe the helper runs with an exit code of their choosing.
package main

import (
	"syscall"
	"unsafe"
)

// Exit code when the helper could not be started or waited on, or protect failed.
// The helper exits with 0, 1, 2, 4 or 5 (ElevatedHost's own), so this one differs.
// Exception: Go's runtime exits with its own 2 when it gives up, e.g. on an unreadable GOMEMLIMIT.
const cannotStart = 3

// ElevatedHost.FilesInUse: the app says it.
const filesInUse = 5

const (
	helperSuffix = ".Helper.exe"
	longestPath  = 32768

	loadLibrarySearchSystem32 = 0x800

	createUnicodeEnvironment   = 0x400
	extendedStartupInfoPresent = 0x80000

	heldRights           = 0x101000 // PROCESS_QUERY_LIMITED_INFORMATION and SYNCHRONIZE: a wait and the exit code
	duplicateCloseSource = 0x1

	attributeMitigationPolicy = 0x20007
	// no extension points (AppInit and the like), no code from a network share, none from a
	// file a low-integrity program could write, and System32 first for a library's name
	mitigations = uint64(1)<<32 | uint64(1)<<52 | uint64(1)<<56 | uint64(1)<<60

	groupLogonID   = 0xC0000000 // SE_GROUP_LOGON_ID: the sign-in's own SID among a token's groups
	sddlRevision   = 1
	largestGroups  = 1 << 20
	sidAndAttrSize = unsafe.Sizeof(syscall.SIDAndAttributes{})
)

var (
	kernel32                          = syscall.NewLazyDLL("kernel32.dll") // already loaded: this program is linked to it
	setDefaultDllDirectories          = kernel32.NewProc("SetDefaultDllDirectories")
	getModuleFileName                 = kernel32.NewProc("GetModuleFileNameW")
	getLongPathName                   = kernel32.NewProc("GetLongPathNameW")
	getSystemDirectory                = kernel32.NewProc("GetSystemDirectoryW")
	getSystemWindowsDirectory         = kernel32.NewProc("GetSystemWindowsDirectoryW")
	getCommandLine                    = kernel32.NewProc("GetCommandLineW")
	createProcess                     = kernel32.NewProc("CreateProcessW")
	initializeProcThreadAttributeList = kernel32.NewProc("InitializeProcThreadAttributeList")
	updateProcThreadAttribute         = kernel32.NewProc("UpdateProcThreadAttribute")

	// System32's alone: Go's syscall package names advapi32.dll as a system library, and
	// SetDefaultDllDirectories has run before any of these is first called.
	advapi32               = syscall.NewLazyDLL("advapi32.dll")
	convertStringSecurity  = advapi32.NewProc("ConvertStringSecurityDescriptorToSecurityDescriptorW")
	getSecurityDescriptorD = advapi32.NewProc("GetSecurityDescriptorDacl")
	setTokenInformation    = advapi32.NewProc("SetTokenInformation")
)

// Must be a package variable: UpdateProcThreadAttribute keeps only its address, which Go's
// collector cannot see, so a local in start could be freed and reused before CreateProcessW
// reads it. The user's GOGC and GOMEMLIMIT decide when the collector runs.
var mitigationPolicy = mitigations

type startupInfoEx struct {
	syscall.StartupInfo
	attributes *byte
}

func main() {
	syscall.ExitProcess(run())
}

func run() (code uint32) {
	defer func() {
		if recover() != nil {
			code = cannotStart // a function this Windows does not have: LazyProc says so by panicking
		}
	}()
	if r, _, _ := setDefaultDllDirectories.Call(loadLibrarySearchSystem32); r == 0 {
		return cannotStart
	}
	helperList, ok := protect()
	if !ok {
		return cannotStart // without the DACL a program of the user's could end what the helper starts
	}
	helper, folder, ok := helperBeside(longName(pathFrom(getModuleFileName, true)))
	windows, system := pathFrom(getSystemWindowsDirectory, false), pathFrom(getSystemDirectory, false)
	if !ok || !fullPath(windows) || !fullPath(system) {
		return cannotStart
	}
	line, _, _ := getCommandLine.Call()
	if line == 0 {
		return cannotStart
	}
	rest := arguments(commandLine(line))
	if !helperWords(rest) {
		return cannotStart
	}
	if elevated() && checkInstall(folder, trustedSID) != "" {
		return cannotStart // the helper and what .NET loads beside it could be changed by someone else (folder.go)
	}
	// a removal has no second try: it waits
	if firstWord(rest) != removalWord && inUse(folder) {
		return filesInUse
	}
	command := append(wide(`"`+helper+`"`), rest...)
	return start(helper, command, folder, environment(windows, system), helperList)
}

// helperWords says whether the arguments start with one of the helper's own first words: --pipe,
// --remove-for-uninstall or --ready-for-install (ElevatedHost.TryParseArgs, ElevatedUninstallJob.Argument,
// ElevatedInstallJob.Argument), as a whole word written plainly. The .NET host reads its own options (--depsfile, --runtimeconfig,
// --additionalprobingpath and others) from the front of the helper's command line, before any of the
// helper's code runs, and stops at the first word it does not know: a line that starts with --pipe
// keeps them all away, so .NET and its settings can come from the helper's own folder only
// (measured with the host's trace on the published helper).
func helperWords(rest []uint16) bool {
	switch firstWord(rest) {
	case "--pipe", removalWord, "--ready-for-install":
		return true
	}
	return false
}

const removalWord = "--remove-for-uninstall"

// firstWord is the first word, as it is written.
func firstWord(rest []uint16) string {
	i := 0
	for i < len(rest) && (rest[i] == ' ' || rest[i] == '\t') {
		i++
	}
	word := i
	for i < len(rest) && rest[i] != ' ' && rest[i] != '\t' {
		i++
	}
	return syscall.UTF16ToString(rest[word:i])
}

// The DACLs of protect, by who is in them: SYSTEM and Administrators everything,
// the sign-in's own SID (in the user's unelevated programs too) the rights below, and the
// owner only reading the list ("OW" takes away an owner's implicit right to change it, which
// matters when the owner is the user, as in an unelevated test, or under the
// "object creator" owner policy). Authenticated Users are left out: query-limited
// information alone is enough to read a process's command line.
const (
	listHead = `(A;;GA;;;SY)(A;;GA;;;BA)`
	listTail = `(A;;0x20000;;;OW)`
	// synchronise only: this list is also every thread's, and on a thread 0x1000 is THREAD_RESUME
	tokenLogonRights = `0x100000`
	// query-limited information and synchronise: exactly what the app's check of its peer opens
	// the helper with (ElevatedPeers, OpenProcess 0x1000), and what a wait needs
	helperLogonRights = `0x101000`
)

// protect sets this program's token's default DACL, which Windows gives
// everything made from now on without a list of its own: this program's later threads, the
// helper's threads, and every program the helper starts (sc.exe, netsh.exe), whose tokens are
// copies of this one. It returns the helper's own list, for CreateProcessW. False when Windows
// will not do either; nothing may then be started.
func protect() (helperList uintptr, ok bool) {
	me, err := syscall.GetCurrentProcess()
	if err != nil {
		return 0, false
	}
	var token syscall.Token
	if syscall.OpenProcessToken(me, syscall.TOKEN_QUERY|syscall.TOKEN_ADJUST_DEFAULT, &token) != nil {
		return 0, false
	}
	defer token.Close()
	logon, ok := logonSID(token)
	if !ok {
		return 0, false
	}
	grant := func(rights string) string {
		if logon == "" {
			return "" // SYSTEM, as Windows Installer runs it, has no sign-in of its own
		}
		return `(A;;` + rights + `;;;` + logon + `)`
	}
	tokenList, ok := descriptor(`D:` + listHead + grant(tokenLogonRights) + listTail)
	if !ok {
		return 0, false
	}
	helperList, ok = descriptor(`D:P` + listHead + grant(helperLogonRights) + listTail)
	if !ok {
		return 0, false
	}
	var present, defaulted int32
	var dacl uintptr // TOKEN_DEFAULT_DACL: a pointer to the list, inside tokenList's memory
	if r, _, _ := getSecurityDescriptorD.Call(tokenList, uintptr(unsafe.Pointer(&present)), uintptr(unsafe.Pointer(&dacl)), uintptr(unsafe.Pointer(&defaulted))); r == 0 || present == 0 || dacl == 0 {
		return 0, false
	}
	if r, _, _ := setTokenInformation.Call(uintptr(token), syscall.TokenDefaultDacl, uintptr(unsafe.Pointer(&dacl)), unsafe.Sizeof(dacl)); r == 0 {
		return 0, false
	}
	return helperList, true
}

// descriptor converts SDDL to a security descriptor in LocalAlloc memory, outside the
// collector's reach. Never freed: the program ends soon.
func descriptor(sddl string) (uintptr, bool) {
	s, err := syscall.UTF16PtrFromString(sddl)
	if err != nil {
		return 0, false
	}
	var sd uintptr
	if r, _, _ := convertStringSecurity.Call(uintptr(unsafe.Pointer(s)), sddlRevision, uintptr(unsafe.Pointer(&sd)), 0); r == 0 || sd == 0 {
		return 0, false
	}
	return sd, true
}

// logonSID returns the token's logon SID (S-1-5-5-x-y) as text: the first group marked as such.
// Empty but ok when there is none (SYSTEM under Windows Installer's service).
func logonSID(token syscall.Token) (string, bool) {
	var n uint32
	syscall.GetTokenInformation(token, syscall.TokenGroups, nil, 0, &n) // says how big; it always "fails"
	if n < 8 || n > largestGroups {
		return "", false
	}
	buf := make([]uint64, (n+7)/8) // TOKEN_GROUPS, aligned for its pointers, which point into it
	if syscall.GetTokenInformation(token, syscall.TokenGroups, (*byte)(unsafe.Pointer(&buf[0])), uint32(len(buf)*8), &n) != nil {
		return "", false
	}
	count := uintptr(*(*uint32)(unsafe.Pointer(&buf[0])))
	if 8+count*sidAndAttrSize > uintptr(len(buf)*8) {
		return "", false
	}
	groups := unsafe.Slice((*syscall.SIDAndAttributes)(unsafe.Add(unsafe.Pointer(&buf[0]), 8)), count)
	for _, g := range groups {
		if g.Attributes&groupLogonID == groupLogonID && g.Sid != nil {
			s, err := g.Sid.String()
			return s, err == nil && isSID(s)
		}
	}
	return "", true
}

// isSID is true for text that can only be a SID in an SDDL string: S-1- and digits and dashes.
func isSID(s string) bool {
	if len(s) < 5 || s[:4] != "S-1-" {
		return false
	}
	for _, c := range s[4:] {
		if c != '-' && (c < '0' || c > '9') {
			return false
		}
	}
	return true
}

// pathFrom asks Windows for a path: the module's own (GetModuleFileNameW takes the module
// first, the folder calls only a buffer). Empty when Windows does not say or it is too long.
func pathFrom(call *syscall.LazyProc, module bool) string {
	buf := make([]uint16, longestPath)
	var n uintptr
	if module {
		n, _, _ = call.Call(0, uintptr(unsafe.Pointer(&buf[0])), uintptr(len(buf)))
	} else {
		n, _, _ = call.Call(uintptr(unsafe.Pointer(&buf[0])), uintptr(len(buf)))
	}
	if n == 0 || n >= uintptr(len(buf)) {
		return ""
	}
	return syscall.UTF16ToString(buf[:n])
}

// longName gives a path in its long form: started by an 8.3 short path, the launcher would name a
// helper that is not there, and its folder check refuses a short name. The path as it is when
// Windows will not say.
func longName(p string) string {
	in, err := syscall.UTF16PtrFromString(p)
	if err != nil {
		return p
	}
	buf := make([]uint16, longestPath)
	n, _, _ := getLongPathName.Call(uintptr(unsafe.Pointer(in)), uintptr(unsafe.Pointer(&buf[0])), uintptr(len(buf)))
	if n == 0 || n >= uintptr(len(buf)) {
		return p
	}
	return syscall.UTF16ToString(buf[:n])
}

// fullPath is true for a path on a drive (C:\...): not a share, a device or a relative path.
func fullPath(p string) bool {
	return len(p) > 3 && (p[0]|0x20) >= 'a' && (p[0]|0x20) <= 'z' && p[1] == ':' && p[2] == '\\'
}

// helperBeside names the managed helper of the launcher at self: X.exe starts X.Helper.exe in its own folder.
func helperBeside(self string) (helper, folder string, ok bool) {
	if !fullPath(self) || len(self) < 5 || !isExe(self[len(self)-4:]) {
		return "", "", false
	}
	end := len(self) - 1
	for self[end] != '\\' {
		end--
	}
	if end == 2 {
		return "", "", false // the top of a drive is never an install folder
	}
	return self[:len(self)-4] + helperSuffix, self[:end], true
}

func isExe(s string) bool {
	return s[0] == '.' && s[1]|0x20 == 'e' && s[2]|0x20 == 'x' && s[3]|0x20 == 'e'
}

// The helper's whole environment: Windows' own locations, a PATH and temp folder only
// administrators can change, and .NET diagnostics (profiler, debugger, diagnostic pipe) off.
// Sorted by name, as Windows wants.
func environment(windows, system string) []string {
	temp := windows + `\SystemTemp`
	return []string{
		`ComSpec=` + system + `\cmd.exe`,
		`DOTNET_EnableDiagnostics=0`,
		`PATH=` + system + `;` + windows,
		`PATHEXT=.COM;.EXE`,
		`SystemDrive=` + windows[:2],
		`SystemRoot=` + windows,
		`TEMP=` + temp,
		`TMP=` + temp,
		`windir=` + windows,
	}
}

// block is an environment as CreateProcessW takes it.
func block(vars []string) []uint16 {
	var b []uint16
	for _, v := range vars {
		b = append(append(b, wide(v)...), 0)
	}
	return append(b, 0)
}

func wide(s string) []uint16 {
	w, err := syscall.UTF16FromString(s)
	if err != nil {
		syscall.ExitProcess(cannotStart) // a NUL in a path: Windows never says one
	}
	return w[:len(w)-1]
}

func commandLine(p uintptr) []uint16 {
	first := *(**uint16)(unsafe.Pointer(&p))
	n := 0
	for *(*uint16)(unsafe.Add(unsafe.Pointer(first), n*2)) != 0 {
		n++
	}
	return unsafe.Slice(first, n)
}

// arguments returns the command line after the program name, unchanged. The name ends by
// Windows' rule: at its closing quote or the first white space.
func arguments(line []uint16) []uint16 {
	quoted := false
	for i, c := range line {
		if c == '"' {
			quoted = !quoted
		} else if !quoted && (c == ' ' || c == '\t') {
			return line[i:]
		}
	}
	return nil
}

// start runs the helper and waits. The helper outlives this program, which the user's programs
// can end (Windows grants the logon that right on elevated programs; removing it would not revoke
// handles already open). So nothing depends on this program once the helper runs: the helper
// finishes, or puts things back as after a closed pipe, and the app reads the result from it.
// The helper gets helperList; its threads and children get the token default (protect).
func start(helper string, command []uint16, folder string, vars []string, helperList uintptr) uint32 {
	const count = 1
	var size uintptr
	initializeProcThreadAttributeList.Call(0, count, 0, uintptr(unsafe.Pointer(&size))) // says how big; it always "fails"
	if size == 0 || size > 4096 {
		return cannotStart
	}
	attributes := make([]byte, size)
	if r, _, _ := initializeProcThreadAttributeList.Call(uintptr(unsafe.Pointer(&attributes[0])), count, 0, uintptr(unsafe.Pointer(&size))); r == 0 {
		return cannotStart
	}
	if r, _, _ := updateProcThreadAttribute.Call(uintptr(unsafe.Pointer(&attributes[0])), 0, attributeMitigationPolicy, uintptr(unsafe.Pointer(&mitigationPolicy)), unsafe.Sizeof(mitigationPolicy), 0, 0); r == 0 {
		return cannotStart
	}

	exe, dir, env := append(wide(helper), 0), append(wide(folder), 0), block(vars)
	command = append(command, 0)
	var info startupInfoEx
	info.Cb = uint32(unsafe.Sizeof(info))
	info.attributes = &attributes[0]
	// the helper's own list, set as Windows makes it; the handle to it is not inheritable
	security := syscall.SecurityAttributes{SecurityDescriptor: helperList}
	security.Length = uint32(unsafe.Sizeof(security))
	var child syscall.ProcessInformation
	// no handle of this program's is inherited, and the helper is named in full, so nothing is searched for
	r, _, _ := createProcess.Call(uintptr(unsafe.Pointer(&exe[0])), uintptr(unsafe.Pointer(&command[0])), uintptr(unsafe.Pointer(&security)), 0, 0,
		createUnicodeEnvironment|extendedStartupInfoPresent,
		uintptr(unsafe.Pointer(&env[0])), uintptr(unsafe.Pointer(&dir[0])), uintptr(unsafe.Pointer(&info)), uintptr(unsafe.Pointer(&child)))
	if r == 0 {
		return cannotStart
	}
	// Both handles carry every right. The thread's is unused; the process's is narrowed to what
	// waiting and reading the exit code need, and the original is closed even if the copy fails.
	syscall.CloseHandle(child.Thread)
	me, _ := syscall.GetCurrentProcess()
	var helperHandle syscall.Handle
	if syscall.DuplicateHandle(me, child.Process, me, &helperHandle, heldRights, false, duplicateCloseSource) != nil {
		return cannotStart // the helper goes on without this program
	}
	if event, err := syscall.WaitForSingleObject(helperHandle, syscall.INFINITE); err != nil || event != syscall.WAIT_OBJECT_0 {
		return cannotStart // the helper goes on without this program
	}
	var code uint32
	if syscall.GetExitCodeProcess(helperHandle, &code) != nil {
		return cannotStart
	}
	return code
}
