//go:build js && wasm

package main

import "syscall/js"

func main() {
	fn := js.FuncOf(func(this js.Value, args []js.Value) interface{} {
		if len(args) < 1 {
			return map[string]interface{}{"error": "missing dex bytes"}
		}
		src := args[0]
		n := src.Get("length").Int()
		buf := make([]byte, n)
		js.CopyBytesToGo(buf, src)

		out, err := Patch(buf)
		if err != nil {
			return map[string]interface{}{"error": err.Error()}
		}
		dst := js.Global().Get("Uint8Array").New(len(out))
		js.CopyBytesToJS(dst, out)
		return dst
	})
	js.Global().Set("dexPatch", fn)
	<-make(chan struct{})
}
