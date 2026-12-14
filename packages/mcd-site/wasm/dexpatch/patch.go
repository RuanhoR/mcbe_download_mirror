package main

import (
	"crypto/sha1"
	"encoding/binary"
	"errors"
	"fmt"
	"hash/adler32"
	"os"
	"strings"
)

const (
	mainActivity = "Lcom/mojang/minecraftpe/MainActivity;"
	loaderClass  = "Lcom/mojang/minecraftpe/SoLoader;"
	contextClass = "Landroid/content/Context;"
	voidDesc     = "V"
	onCreateName = "onCreate"
	loadName     = "loadLibrary"
)

type header struct {
	fileSize, mapOff, stringOff, stringSize, typeOff, typeSize, protoOff, protoSize, fieldOff, fieldSize, methodOff, methodSize, classOff, classSize uint32
}

type classDef struct {
	classIdx, access, superIdx, interfacesOff, sourceFileIdx, annotationsOff, classDataOff, staticValuesOff uint32
}

type methodRef struct{ classIdx, protoIdx, nameIdx uint32 }

func u16(d []byte, o int) uint16 { return binary.LittleEndian.Uint16(d[o:]) }
func u32(d []byte, o int) uint32 { return binary.LittleEndian.Uint32(d[o:]) }

func putU16(b []byte, o int, v uint16) { binary.LittleEndian.PutUint16(b[o:], v) }
func putU32(b []byte, o int, v uint32) { binary.LittleEndian.PutUint32(b[o:], v) }

func readUleb(d []byte, o *int) uint32 {
	var result uint32
	var shift uint
	for {
		b := d[*o]
		*o++
		result |= uint32(b&0x7f) << shift
		if b&0x80 == 0 {
			return result
		}
		shift += 7
	}
}

func appendUleb(dst []byte, v uint32) []byte {
	for {
		b := byte(v & 0x7f)
		v >>= 7
		if v != 0 {
			b |= 0x80
		}
		dst = append(dst, b)
		if v == 0 {
			return dst
		}
	}
}

func align4(b []byte) []byte {
	for len(b)%4 != 0 {
		b = append(b, 0)
	}
	return b
}

type ent struct {
	idx1, idx2, idx3 uint32
}

func parseHeader(d []byte) (header, error) {
	if len(d) < 112 || string(d[:4]) != "dex\n" {
		return header{}, errors.New("not a dex file")
	}
	return header{
		fileSize: u32(d, 32), mapOff: u32(d, 52), stringSize: u32(d, 56), stringOff: u32(d, 60),
		typeSize: u32(d, 64), typeOff: u32(d, 68), protoSize: u32(d, 72), protoOff: u32(d, 76), fieldSize: u32(d, 80), fieldOff: u32(d, 84),
		methodSize: u32(d, 88), methodOff: u32(d, 92), classSize: u32(d, 96), classOff: u32(d, 100),
	}, nil
}

func readMutf(d []byte, off uint32) string {
	o := int(off)
	n := readUleb(d, &o)
	return string(d[o : o+int(n)])
}

func stringMap(d []byte, h header) map[string]uint32 {
	m := make(map[string]uint32, h.stringSize)
	for i := uint32(0); i < h.stringSize; i++ {
		off := u32(d, int(h.stringOff)+int(i)*4)
		m[readMutf(d, off)] = i
	}
	return m
}

func typeName(d []byte, h header, idx uint32) string {
	so := u32(d, int(h.stringOff)+int(u32(d, int(h.typeOff)+int(idx)*4))*4)
	return readMutf(d, so)
}

func methodName(d []byte, h header, idx uint32) string {
	m := u32(d, int(h.methodOff)+int(idx)*8+4)
	so := u32(d, int(h.stringOff)+int(m)*4)
	return readMutf(d, so)
}

type classData struct {
	staticFields, instanceFields, directMethods, virtualMethods []ent
}

func parseClassData(d []byte, off uint32) classData {
	o := int(off)
	var cd classData
	sf := readUleb(d, &o)
	ifv := readUleb(d, &o)
	dm := readUleb(d, &o)
	vm := readUleb(d, &o)
	for i := uint32(0); i < sf; i++ {
		idx := readUleb(d, &o)
		acc := readUleb(d, &o)
		cd.staticFields = append(cd.staticFields, ent{idx, acc, 0})
	}
	for i := uint32(0); i < ifv; i++ {
		idx := readUleb(d, &o)
		acc := readUleb(d, &o)
		cd.instanceFields = append(cd.instanceFields, ent{idx, acc, 0})
	}
	mid := uint32(0)
	for i := uint32(0); i < dm; i++ {
		diff := readUleb(d, &o)
		acc := readUleb(d, &o)
		code := readUleb(d, &o)
		mid += diff
		cd.directMethods = append(cd.directMethods, ent{mid, acc, code})
	}
	mid = 0
	for i := uint32(0); i < vm; i++ {
		diff := readUleb(d, &o)
		acc := readUleb(d, &o)
		code := readUleb(d, &o)
		mid += diff
		cd.virtualMethods = append(cd.virtualMethods, ent{mid, acc, code})
	}
	return cd
}

func writeClassData(cd classData, codeOffFor func(uint32) uint32) []byte {
	var out []byte
	writeEnts := func(list []ent) {
		mid := uint32(0)
		for _, e := range list {
			out = appendUleb(out, e.idx1-mid)
			mid = e.idx1
			out = appendUleb(out, e.idx2)
			out = appendUleb(out, codeOffFor(e.idx3))
		}
	}
	writeFields := func(list []ent) {
		idx := uint32(0)
		for _, e := range list {
			out = appendUleb(out, e.idx1-idx)
			idx = e.idx1
			out = appendUleb(out, e.idx2)
		}
	}
	out = appendUleb(out, uint32(len(cd.staticFields)))
	out = appendUleb(out, uint32(len(cd.instanceFields)))
	out = appendUleb(out, uint32(len(cd.directMethods)))
	out = appendUleb(out, uint32(len(cd.virtualMethods)))
	writeFields(cd.staticFields)
	writeFields(cd.instanceFields)
	writeEnts(cd.directMethods)
	writeEnts(cd.virtualMethods)
	return out
}

type codeItem struct {
	regs, ins, outs, tries uint16
	insns                  []byte
	tryBytes, handlerBytes []byte
}

func parseCode(d []byte, off uint32) codeItem {
	o := int(off)
	ci := codeItem{}
	ci.regs = u16(d, o)
	ci.ins = u16(d, o+2)
	ci.outs = u16(d, o+4)
	ci.tries = u16(d, o+6)
	n := int(u32(d, o+12))
	o += 12
	ci.insns = append([]byte(nil), d[o:o+n*2]...)
	o += n * 2
	if ci.tries > 0 && n%4 == 0 {
		o += 2
	}
	if ci.tries > 0 {
		tb := d[o : o+int(ci.tries)*8]
		o += len(tb)
		ci.tryBytes = append([]byte(nil), tb...)
		// encoded_catch_handler_list: uleb count + handlers（保留原字节）
		start := o
		cnt := readUleb(d, &o)
		for i := uint32(0); i < cnt; i++ {
			size := readUleb(d, &o)
			o += int(size) * 4 // (type_idx, addr) 对
			if size == 0 {
				readUleb(d, &o)
			}
		}
		ci.handlerBytes = append([]byte(nil), d[start:o]...)
	}
	return ci
}

func (ci codeItem) patch(invokeUnits []byte, methodIdx uint16) []byte {
	units := len(ci.insns) / 2
	var out []byte
	out = make([]byte, 12)
	putU16(out, 0, ci.regs)
	putU16(out, 2, ci.ins)
	putU16(out, 4, ci.outs)
	putU16(out, 6, ci.tries)
	putU32(out, 8, 0) // debug_info_off = 0
	var sz [4]byte
	putU32(sz[:], 0, uint32(units+3))
	out = append(out, sz[:]...)
	inv := append([]byte(nil), invokeUnits...)
	putU16(inv, 2, methodIdx)
	out = append(out, inv...)
	out = append(out, ci.insns...)
	if ci.tries > 0 && (units+3)%4 == 0 {
		out = append(out, 0, 0)
	}
	if ci.tries > 0 {
		tb := append([]byte(nil), ci.tryBytes...)
		for i := 0; i < len(tb); i += 8 {
			putU32(tb, i, u32(tb, i)+3)
		}
		out = append(out, tb...)
		out = append(out, ci.handlerBytes...)
	}
	return out
}

// Patch 把 MainActivity.onCreate 开头插入 SoLoader.loadLibrary(Context)。
func Patch(d []byte) ([]byte, error) {
	h, err := parseHeader(d)
	if err != nil {
		return nil, err
	}
	strings := stringMap(d, h)

	findType := func(name string) (uint32, bool) {
		for i := uint32(0); i < h.typeSize; i++ {
			if typeName(d, h, i) == name {
				return i, true
			}
		}
		return 0, false
	}

	// 找 MainActivity 的 onCreate
	var targetClass int
	var targetIdx, targetCode uint32
	var found bool
	for ci := uint32(0); ci < h.classSize; ci++ {
		o := int(h.classOff) + int(ci)*32
		if typeName(d, h, u32(d, o)) != mainActivity {
			continue
		}
		targetClass = int(ci)
		cd := parseClassData(d, u32(d, o+24))
		check := func(list []ent) {
			for _, m := range list {
				if methodName(d, h, m.idx1) == onCreateName && m.idx3 != 0 {
					targetIdx, targetCode, found = m.idx1, m.idx3, true
				}
			}
		}
		check(cd.directMethods)
		check(cd.virtualMethods)
		break
	}
	if os.Getenv("DEXPATCH_DEBUG") != "" {
		fmt.Fprintf(os.Stderr, "targetIdx=%d targetCode=%d\n", targetIdx, targetCode)
	}
	if !found {
		return nil, errors.New("MainActivity.onCreate not found")
	}
	loaderIdx, hasLoader := findType(loaderClass)
	// 幂等：onCreate 已经指向 SoLoader.loadLibrary
	if typeName(d, h, uint32(u16(d, int(h.methodOff)+int(targetIdx)*8))) == loaderClass {
		return append([]byte(nil), d...), nil
	}
	ctxIdx, hasCtx := findType(contextClass)
	voidIdx, hasVoid := findType(voidDesc)

	// 计算新增内容
	strDatas := make(map[string][]byte)
	appendString := func(s string) uint32 {
		if v, ok := strings[s]; ok {
			return v
		}
		if _, ok := strDatas[s]; !ok {
			b := []byte{byte(len(s) + 1)}
			b = append(b, []byte(s)...)
			b = append(b, 0)
			strDatas[s] = b
		}
		return 0 // 稍后按顺序分配
	}
	needStrings := []string{}
	addStr := func(s string) uint32 {
		if v, ok := strings[s]; ok {
			return v
		}
		for i, x := range needStrings {
			if x == s {
				return h.stringSize + uint32(i)
			}
		}
		needStrings = append(needStrings, s)
		appendString(s)
		return h.stringSize + uint32(len(needStrings)) - 1
	}
	loaderNameIdx := addStr(loaderClass)
	loadNameIdx := addStr(loadName)
	ctxStrIdx := addStr(contextClass)
	voidStrIdx := addStr(voidDesc)
	shortyIdx := addStr("VL")

	newType := func(name string, strIdx uint32, existing bool, idx uint32) uint32 {
		if existing {
			return idx
		}
		return h.typeSize
	}
	loaderType := newType(loaderClass, loaderNameIdx, hasLoader, loaderIdx)
	ctxType := newType(contextClass, ctxStrIdx, hasCtx, ctxIdx)
	voidType := newType(voidDesc, voidStrIdx, hasVoid, voidIdx)
	extraTypes := uint32(0)
	if !hasLoader {
		extraTypes++
	}
	if !hasCtx {
		extraTypes++
	}
	if !hasVoid {
		extraTypes++
	}

	// 新 proto: (Context)V
	protoIdx := h.protoSize
	// 新 method_id
	methodIdx := h.methodSize

	// 原 class_data / code_item
	hdrClassOff := int(h.classOff) + targetClass*32
	cd := parseClassData(d, u32(d, hdrClassOff+24))
	ci := parseCode(d, targetCode)
	p0 := int(ci.regs) - int(ci.ins) // onCreate 是实例方法，ins 含 this
	if p0 < 0 {
		return nil, errors.New("bad register layout")
	}
	// invoke-static {vP0}, method@idx : 35c 格式，3 个 code unit
	invoke := []byte{0x71, byte(0x10 | (p0 & 0x0f)), 0, 0, 0, 0}

	out := append([]byte(nil), d...)
	pos := uint32(len(out))
	alignPos := func() {
		for pos%4 != 0 {
			out = append(out, 0)
			pos++
		}
	}
	stringDataOffs := make([]uint32, len(needStrings))
	alignPos()
	for i, s := range needStrings {
		stringDataOffs[i] = pos
		b := []byte{byte(len(s) + 1)}
		b = append(b, []byte(s)...)
		b = append(b, 0)
		out = append(out, b...)
		pos += uint32(len(b))
	}

	// type_list: (Context)
	alignPos()
	typeListOff := pos
	tl := make([]byte, 6)
	putU32(tl, 0, 1)
	putU16(tl, 4, uint16(ctxType))
	out = append(out, tl...)
	pos += uint32(len(tl))

	alignPos()
	newStringIdsOff := pos
	for _, off := range stringDataOffs {
		var b [4]byte
		putU32(b[:], 0, off)
		out = append(out, b[:]...)
	}
	out = append(out, d[int(h.stringOff):int(h.stringOff+h.stringSize*4)]...)
	pos += uint32(h.stringSize*4 + uint32(len(stringDataOffs))*4)

	alignPos()
	newTypeOff := pos
	out = append(out, d[int(h.typeOff):int(h.typeOff+h.typeSize*4)]...)
	for _, off := range []uint32{loaderNameIdx, ctxStrIdx, voidStrIdx} {
		_ = off
	}
	// 新增 type_id 指向对应字符串索引；已有类型只复用、不新增
	appendTypeId := func(strIdx uint32) {
		var b [4]byte
		putU32(b[:], 0, u32(d, int(h.stringOff)+int(strIdx)*4))
		out = append(out, b[:]...)
	}
	if !hasLoader {
		appendTypeId(loaderNameIdx)
	}
	if !hasCtx {
		appendTypeId(ctxStrIdx)
	}
	if !hasVoid {
		appendTypeId(voidStrIdx)
	}
	pos += uint32(h.typeSize*4 + extraTypes*4)

	alignPos()
	newProtoOff := pos
	out = append(out, d[int(h.protoOff):int(h.protoOff+h.protoSize*12)]...)
	var pb [12]byte
	putU32(pb[:], 0, shortyIdx)
	putU32(pb[:], 4, voidType)
	putU32(pb[:], 8, typeListOff)
	out = append(out, pb[:]...)
	pos += uint32(h.protoSize*12 + 12)

	alignPos()
	newFieldOff := pos
	out = append(out, d[int(h.fieldOff):int(h.fieldOff+h.fieldSize*8)]...)
	pos += uint32(h.fieldSize * 8)

	alignPos()
	newMethodOff := pos
	out = append(out, d[int(h.methodOff):int(h.methodOff+h.methodSize*8)]...)
	// method_id_item: class_idx(u2) + proto_idx(u2) + name_idx(u4) = 8 字节
	var mb [8]byte
	putU16(mb[:], 0, uint16(loaderType))
	putU16(mb[:], 2, uint16(protoIdx))
	putU32(mb[:], 4, loadNameIdx)
	out = append(out, mb[:]...)
	pos += uint32(h.methodSize*8 + 8)

	alignPos()
	codeOff := pos
	codeBytes := ci.patch(invoke, uint16(methodIdx))
	out = append(out, codeBytes...)
	pos += uint32(len(codeBytes))

	alignPos()
	classDataOff := pos
	newCd := writeClassData(cd, func(mid uint32) uint32 {
		if mid == targetIdx {
			return codeOff
		}
		return cdCode(cd, mid)
	})
	out = append(out, newCd...)
	pos += uint32(len(newCd))

	alignPos()
	newClassOff := pos
	out = append(out, d[int(h.classOff):int(h.classOff+h.classSize*32)]...)
	var cb [32]byte
	copy(cb[:], d[int(h.classOff)+targetClass*32:int(h.classOff)+targetClass*32+32])
	putU32(cb[:], 24, classDataOff)
	// 覆盖第 targetClass 条
	copy(out[int(newClassOff)+targetClass*32:int(newClassOff)+targetClass*32+32], cb[:])
	pos += uint32(h.classSize * 32)

	// 只保留顶层 section 的 map 条目（按 type 升序、offset 也随之升序），
	// data 区里的 class_data/code_item 等不列入，避免顺序校验失败。
	alignPos()
	newMapOff := pos
	type mapEntry struct {
		typ, unused  uint16
		size, offset uint32
	}
	maps := []mapEntry{
		{0x0000, 0, 1, 0},
		{0x0001, 0, h.stringSize + uint32(len(needStrings)), newStringIdsOff},
		{0x0002, 0, h.typeSize + extraTypes, newTypeOff},
		{0x0003, 0, h.protoSize + 1, newProtoOff},
		{0x0004, 0, h.fieldSize, newFieldOff},
		{0x0005, 0, h.methodSize + 1, newMethodOff},
		{0x0006, 0, h.classSize, newClassOff},
		{0x1000, 0, 1, newMapOff},
	}
	var cntBytes [4]byte
	putU32(cntBytes[:], 0, uint32(len(maps)))
	out = append(out, cntBytes[:]...)
	pos += 4
	for _, m := range maps {
		var mb [12]byte
		putU16(mb[:], 0, m.typ)
		putU16(mb[:], 2, m.unused)
		putU32(mb[:], 4, m.size)
		putU32(mb[:], 8, m.offset)
		out = append(out, mb[:]...)
		pos += 12
	}

	// 更新 header
	putU32(out, 32, uint32(len(out)))
	putU32(out, 52, newMapOff)
	putU32(out, 56, uint32(h.stringSize)+uint32(len(needStrings)))
	putU32(out, 60, newStringIdsOff)
	putU32(out, 64, h.typeSize+extraTypes)
	putU32(out, 68, newTypeOff)
	putU32(out, 72, h.protoSize+1)
	putU32(out, 80, h.fieldSize)
	putU32(out, 84, newFieldOff)
	putU32(out, 76, newProtoOff)
	putU32(out, 88, h.methodSize+1)
	putU32(out, 92, newMethodOff)
	putU32(out, 96, h.classSize)
	putU32(out, 100, newClassOff)

	// checksum / signature
	sig := sha1.Sum(out[32:])
	copy(out[12:32], sig[:])
	ah := adler32.New()
	_, _ = ah.Write(out[12:])
	putU32(out, 8, ah.Sum32())

	return out, nil
}

func cdCode(cd classData, mid uint32) uint32 {
	for _, m := range cd.directMethods {
		if m.idx1 == mid {
			return m.idx3
		}
	}
	for _, m := range cd.virtualMethods {
		if m.idx1 == mid {
			return m.idx3
		}
	}
	return 0
}

var _ = strings.Contains
