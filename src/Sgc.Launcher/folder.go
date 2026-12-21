// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// The launcher's own check of its folder (docs/elevated-helper.md "The launcher"; docs/decisions.md).
// Elevated, it starts nothing unless its folder and everything in it can be changed by
// Administrators, SYSTEM and TrustedInstaller alone, and no one else can delete, rename, take over
// or change the permissions of the folders above it, up to the drive's root. The rule is
// Sgc.Core's AdminOnly.CheckInstall, which the app runs before the administrator prompt; it is
// checked again here, elevated, because .NET loads the libraries and settings files beside the
// helper before any of the helper's own code runs, and the folder could change after the app's
// check. Unelevated it checks nothing: a program of the person's own then gains no rights from it.
package main

import (
	"syscall"
	"unsafe"
)

const (
	sidAdministrators   = "S-1-5-32-544"
	sidSystem           = "S-1-5-18"
	sidTrustedInstaller = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"
	sidCreatorOwner     = "S-1-3-0"

	// What may change a thing or what is inside it: write data, append data, write extended
	// attributes, write attributes, delete, delete child, write DAC, write owner, generic all,
	// generic write, maximum allowed (AdminOnly.TargetMask).
	targetMask = 0x2 | 0x4 | 0x10 | 0x100 | 0x10000 | 0x40 | 0x40000 | 0x80000 | 0x10000000 | 0x40000000 | 0x02000000
	// A folder above only has to stay where it is with its permissions: others may add to it, as
	// every user may to a drive's root, but not delete or rename what is in it or change it
	// (AdminOnly.ParentMask).
	parentMask = 0x40 | 0x10000 | 0x40000 | 0x80000 | 0x10000000 | 0x02000000

	treeMostEntries = 20000 // AdminOnly.TreeMostEntries: more is refused, not skipped
	treeMostDepth   = 32

	tokenElevation      = 20 // TOKEN_INFORMATION_CLASS: TOKEN_ELEVATION
	tokenIntegrityLevel = 25 // TOKEN_MANDATORY_LABEL
	highIntegrity       = 0x3000

	seFileObject = 1
	ownerInfo    = 0x1 // OWNER_SECURITY_INFORMATION
	daclInfo     = 0x4 // DACL_SECURITY_INFORMATION

	readControl        = 0x20000
	fileReadAttributes = 0x80
	fileListDirectory  = 0x1
	synchronizeRight   = 0x100000
	shareAll           = 0x7
	backupSemantics    = 0x02000000 // needed to open a folder
	openReparsePoint   = 0x00200000 // the link itself, never where it leads
	attributeDirectory = 0x10
	attributeReparse   = 0x400
	driveFixed         = 3

	fileIDBothDirectoryInfo        = 10
	fileIDBothDirectoryRestartInfo = 11
	errorNoMoreFiles               = 18
	listBuffer                     = 64 << 10

	aceAllowed               = 0
	aceDenied                = 1
	aceDeniedObject          = 6
	aceAllowedCallback       = 9
	aceDeniedCallback        = 10
	aceDeniedCallbackObject  = 12
	inheritOnlyAce           = 0x08
	cstrEqual                = 2
	finalPathPrefix          = `\\?\`
	finalPathPrefixUNCMarker = `UNC\`
)

var (
	getFinalPathNameByHandle = kernel32.NewProc("GetFinalPathNameByHandleW")
	getDriveType             = kernel32.NewProc("GetDriveTypeW")
	compareStringOrdinal     = kernel32.NewProc("CompareStringOrdinal")
	getFileInformationEx     = kernel32.NewProc("GetFileInformationByHandleEx")
	getSecurityInfo          = advapi32.NewProc("GetSecurityInfo")
)

// trustedSID is the rule's own list: the accounts that may change an install.
func trustedSID(sid string) bool {
	return sid == sidAdministrators || sid == sidSystem || sid == sidTrustedInstaller
}

// elevated says whether this program runs with an administrator's rights: its token says it is
// elevated, or its integrity level is High or above (SYSTEM's is above). True when either cannot
// be read, so a failure to read leads to the check, never past it.
func elevated() bool {
	me, err := syscall.GetCurrentProcess()
	if err != nil {
		return true
	}
	var token syscall.Token
	if syscall.OpenProcessToken(me, syscall.TOKEN_QUERY, &token) != nil {
		return true
	}
	defer token.Close()
	var is, n uint32 // TOKEN_ELEVATION: one DWORD, nonzero when elevated
	if syscall.GetTokenInformation(token, tokenElevation, (*byte)(unsafe.Pointer(&is)), 4, &n) != nil || is != 0 {
		return true
	}
	var label [16]uint64 // TOKEN_MANDATORY_LABEL and the SID it points to, which follows it
	if syscall.GetTokenInformation(token, tokenIntegrityLevel, (*byte)(unsafe.Pointer(&label[0])), uint32(len(label)*8), &n) != nil {
		return true
	}
	sid := (*syscall.SIDAndAttributes)(unsafe.Pointer(&label[0])).Sid
	if sid == nil {
		return true
	}
	s, err := sid.String()
	return err != nil || atLeastHigh(s)
}

// atLeastHigh reads a mandatory label (S-1-16-RID): true for High (0x3000) and above, and for anything else it cannot read.
func atLeastHigh(label string) bool {
	const prefix = "S-1-16-"
	if len(label) <= len(prefix) || len(label) > len(prefix)+10 || label[:len(prefix)] != prefix {
		return true
	}
	rid := uint64(0)
	for _, c := range label[len(prefix):] {
		if c < '0' || c > '9' {
			return true
		}
		rid = rid*10 + uint64(c-'0')
	}
	return rid >= highIntegrity
}

// checkInstall is AdminOnly.CheckInstall for the launcher's folder: empty when it passes,
// otherwise why not. The folders above come first, from the drive's root down: a folder that
// passes cannot then be renamed, emptied or replaced by anyone else, so each one holds what
// is checked below it in place.
func checkInstall(folder string, trust func(string) bool) string {
	if !fullPath(folder) || folder[len(folder)-1] == '\\' {
		return folder + " is not a full path"
	}
	root, err := syscall.UTF16PtrFromString(folder[:3])
	if err != nil {
		return folder + " is not a path"
	}
	if r, _, _ := getDriveType.Call(uintptr(unsafe.Pointer(root))); r != driveFixed {
		return folder[:3] + " is not a fixed drive"
	}
	for i := 2; i < len(folder); i++ {
		if folder[i] != '\\' {
			continue
		}
		above := folder[:i]
		if i == 2 {
			above = folder[:3] // the root keeps its backslash
		}
		if reason := checkOne(above, true, true, trust); reason != "" {
			return reason
		}
	}
	seen := 0
	return walk(folder, true, 0, &seen, trust)
}

// checkOne opens one folder or file and checks its permissions, by the parent rule or the strict one.
func checkOne(path string, dir, parent bool, trust func(string) bool) string {
	h, reason := open(path, dir)
	if reason != "" {
		return reason
	}
	defer syscall.CloseHandle(h)
	return checkSecurity(path, h, parent, trust)
}

// walk checks a folder or file by the strict rule, and everything inside a folder.
func walk(path string, dir bool, depth int, seen *int, trust func(string) bool) string {
	h, reason := open(path, dir)
	if reason != "" {
		return reason
	}
	defer syscall.CloseHandle(h)
	if reason := checkSecurity(path, h, false, trust); reason != "" || !dir {
		return reason
	}
	if depth >= treeMostDepth {
		return path + " is too deep"
	}
	children, ok := list(h)
	if !ok {
		return path + " cannot be listed"
	}
	for _, c := range children {
		child := path + `\` + c.name
		if c.attributes&attributeReparse != 0 {
			return child + " is a link"
		}
		if *seen++; *seen > treeMostEntries {
			return path + " holds too many items"
		}
		if reason := walk(child, c.attributes&attributeDirectory != 0, depth+1, seen, trust); reason != "" {
			return reason
		}
	}
	return ""
}

// open opens a folder or file to read its permissions and, for a folder, its list, never through
// a link (SafeFs.OpenRoot). Refused: a link itself, the wrong kind, a file with another name
// (a hard link), and a path that leads somewhere else (a link or a substituted drive above it,
// or a short 8.3 name).
func open(path string, dir bool) (syscall.Handle, string) {
	name, err := syscall.UTF16PtrFromString(path)
	if err != nil {
		return 0, path + " is not a path"
	}
	access := uint32(readControl | fileReadAttributes | synchronizeRight)
	if dir {
		access |= fileListDirectory
	}
	h, err := syscall.CreateFile(name, access, shareAll, nil, syscall.OPEN_EXISTING, backupSemantics|openReparsePoint, 0)
	if err != nil {
		return 0, path + " cannot be opened"
	}
	var info syscall.ByHandleFileInformation
	reason := ""
	switch {
	case syscall.GetFileInformationByHandle(h, &info) != nil:
		reason = path + " cannot be read"
	case info.FileAttributes&attributeReparse != 0:
		reason = path + " is a link"
	case (info.FileAttributes&attributeDirectory != 0) != dir:
		reason = path + " is not the kind it was"
	case !dir && info.NumberOfLinks != 1:
		reason = path + " has another name"
	case !sameName(h, path):
		reason = path + " leads somewhere else"
	}
	if reason != "" {
		syscall.CloseHandle(h)
		return 0, reason
	}
	return h, ""
}

// sameName says whether Windows' own name for what h opened is path, ignoring case.
func sameName(h syscall.Handle, path string) bool {
	buf := make([]uint16, longestPath)
	n, _, _ := getFinalPathNameByHandle.Call(uintptr(h), uintptr(unsafe.Pointer(&buf[0])), uintptr(len(buf)), 0)
	if n == 0 || n >= uintptr(len(buf)) {
		return false
	}
	final := syscall.UTF16ToString(buf[:n])
	if len(final) < len(finalPathPrefix) || final[:len(finalPathPrefix)] != finalPathPrefix {
		return false
	}
	final = final[len(finalPathPrefix):]
	if len(final) >= len(finalPathPrefixUNCMarker) && final[:len(finalPathPrefixUNCMarker)] == finalPathPrefixUNCMarker {
		return false
	}
	return equalFold(trimSlash(final), trimSlash(path))
}

func trimSlash(s string) string {
	for len(s) > 0 && s[len(s)-1] == '\\' {
		s = s[:len(s)-1]
	}
	return s
}

// equalFold compares as Windows compares file names: ordinal, with its own upper-case table.
func equalFold(a, b string) bool {
	wa, errA := syscall.UTF16FromString(a)
	wb, errB := syscall.UTF16FromString(b)
	if errA != nil || errB != nil {
		return false
	}
	r, _, _ := compareStringOrdinal.Call(uintptr(unsafe.Pointer(&wa[0])), uintptr(len(wa)-1), uintptr(unsafe.Pointer(&wb[0])), uintptr(len(wb)-1), 1)
	return r == cstrEqual
}

type entry struct {
	name       string
	attributes uint32
}

// list reads a folder's entries from its handle (FILE_ID_BOTH_DIR_INFO), without "." and "..".
func list(h syscall.Handle) ([]entry, bool) {
	buf := make([]uint64, listBuffer/8) // aligned for the entries, which start on 8-byte boundaries
	raw := unsafe.Slice((*byte)(unsafe.Pointer(&buf[0])), listBuffer)
	var out []entry
	for class := uintptr(fileIDBothDirectoryRestartInfo); ; class = fileIDBothDirectoryInfo {
		if r, _, e := getFileInformationEx.Call(uintptr(h), class, uintptr(unsafe.Pointer(&buf[0])), listBuffer); r == 0 {
			return out, e == syscall.Errno(errorNoMoreFiles)
		}
		for at := 0; ; {
			if at+104 > len(raw) {
				return nil, false
			}
			next := int(*(*uint32)(unsafe.Pointer(&raw[at])))
			attributes := *(*uint32)(unsafe.Pointer(&raw[at+56]))
			size := int(*(*uint32)(unsafe.Pointer(&raw[at+60])))
			if size%2 != 0 || at+104+size > len(raw) || (next != 0 && (next < 104+size || next%8 != 0)) {
				return nil, false
			}
			name := syscall.UTF16ToString(unsafe.Slice((*uint16)(unsafe.Pointer(&raw[at+104])), size/2))
			if name != "." && name != ".." {
				if !plainName(name, size/2) {
					return nil, false
				}
				if out = append(out, entry{name, attributes}); len(out) > treeMostEntries {
					return nil, false
				}
			}
			if next == 0 {
				break
			}
			at += next
		}
	}
}

// plainName refuses what no name in a folder can be: empty, with a separator, a colon or a NUL.
func plainName(name string, units int) bool {
	if len(name) == 0 || len(syscall.StringToUTF16(name))-1 != units {
		return false // a NUL inside: UTF16ToString stopped early
	}
	for _, c := range name {
		if c == '\\' || c == '/' || c == ':' {
			return false
		}
	}
	return true
}

// checkSecurity reads the owner and permission list of what h opened and applies the rule.
func checkSecurity(path string, h syscall.Handle, parent bool, trust func(string) bool) string {
	var owner, dacl unsafe.Pointer // into sd, which Windows allocated: not memory the collector moves
	var sd uintptr
	if r, _, _ := getSecurityInfo.Call(uintptr(h), seFileObject, ownerInfo|daclInfo, uintptr(unsafe.Pointer(&owner)), 0, uintptr(unsafe.Pointer(&dacl)), 0, uintptr(unsafe.Pointer(&sd))); r != 0 || sd == 0 {
		return path + " has permissions that cannot be read"
	}
	defer syscall.LocalFree(syscall.Handle(sd))
	return judge(path, owner, dacl, parent, trust)
}

// judge is AdminOnly.CheckDescriptor: the owner must be trusted, and no one else may be allowed
// a right in the mask. An entry only for what is made inside does not count for a folder above,
// nor CREATOR OWNER's, which goes to each new item's maker. Denying entries are skipped. Any entry
// of another kind is refused: files never carry object entries, which the C# rule would read.
// The list is read by hand, every length checked against the list's own size.
func judge(what string, owner, dacl unsafe.Pointer, parent bool, trust func(string) bool) string {
	if owner == nil {
		return what + " has no owner"
	}
	o, err := (*syscall.SID)(owner).String()
	if err != nil {
		return what + " has an owner that cannot be read"
	}
	if !trust(o) {
		return what + " is owned by " + o
	}
	if dacl == nil {
		return what + " has no permissions list, so everyone can change it"
	}
	unreadable := what + " has a permission entry that cannot be checked"
	size := int(*(*uint16)(unsafe.Add(dacl, 2)))
	count := int(*(*uint16)(unsafe.Add(dacl, 4)))
	if size < 8 {
		return unreadable
	}
	acl := unsafe.Slice((*byte)(dacl), size)
	mask := uint32(targetMask)
	if parent {
		mask = parentMask
	}
	at := 8
	for i := 0; i < count; i++ {
		if at+8 > len(acl) {
			return unreadable
		}
		kind, flags, aceSize := acl[at], acl[at+1], int(acl[at+2])|int(acl[at+3])<<8
		if aceSize < 8 || at+aceSize > len(acl) {
			return unreadable
		}
		switch kind {
		case aceDenied, aceDeniedObject, aceDeniedCallback, aceDeniedCallbackObject:
		case aceAllowed, aceAllowedCallback:
			rights := uint32(acl[at+4]) | uint32(acl[at+5])<<8 | uint32(acl[at+6])<<16 | uint32(acl[at+7])<<24
			if rights&mask == 0 {
				break
			}
			sid, ok := sidIn(acl[at+8 : at+aceSize])
			if !ok {
				return unreadable
			}
			if trust(sid) || flags&inheritOnlyAce != 0 && (parent || sid == sidCreatorOwner) {
				break
			}
			return what + " can be changed by " + sid
		default:
			return unreadable
		}
		at += aceSize
	}
	return ""
}

// sidIn reads the SID at the start of b, which must hold all of it.
func sidIn(b []byte) (string, bool) {
	if len(b) < 8 || b[0] != 1 || b[1] > 15 || 8+4*int(b[1]) > len(b) {
		return "", false
	}
	s, err := (*syscall.SID)(unsafe.Pointer(&b[0])).String()
	return s, err == nil && isSID(s)
}
