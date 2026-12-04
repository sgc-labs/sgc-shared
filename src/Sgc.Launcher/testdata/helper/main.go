// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// Stands in for the managed helper in the launcher's tests: writes down what it was given
// to the file named by its first argument, then ends with 37, or waits when told to.
package main

import (
	"fmt"
	"os"
	"strings"
	"syscall"
	"time"
	"unsafe"
)

func main() {
	var policy [3]uint32 // extension points, image loads, as Windows has them for this process
	get := syscall.NewLazyDLL("kernel32.dll").NewProc("GetProcessMitigationPolicy")
	me, _ := syscall.GetCurrentProcess()
	get.Call(uintptr(me), 6, uintptr(unsafe.Pointer(&policy[0])), 4)
	get.Call(uintptr(me), 10, uintptr(unsafe.Pointer(&policy[1])), 4)
	exe, _ := os.Executable()
	cwd, _ := os.Getwd()
	out := fmt.Sprintf("pid=%d\nparent=%d\nexe=%s\ncwd=%s\nextension=%d\nimages=%d\nargs=%q\n--\n%s\n", os.Getpid(), os.Getppid(), exe, cwd, policy[0], policy[1], os.Args[1:], strings.Join(os.Environ(), "\n"))
	if err := os.WriteFile(os.Args[1]+".part", []byte(out), 0o600); err != nil {
		os.Exit(90)
	}
	os.Rename(os.Args[1]+".part", os.Args[1])
	if len(os.Args) > 2 && os.Args[2] == "wait" {
		time.Sleep(2 * time.Minute)
	}
	os.Exit(37)
}
