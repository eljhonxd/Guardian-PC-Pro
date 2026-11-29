package main

import (
	"bytes"
	"encoding/binary"
	"testing"
)

func frame(key, body []byte) *bytes.Reader {
	data := binary.LittleEndian.AppendUint16(nil, uint16(len(key)))
	return bytes.NewReader(append(append(data, key...), body...))
}

func TestRoundTripAndRejectDamage(t *testing.T) {
	var key bytes.Buffer
	if err := run("generate", nil, &key); err != nil {
		t.Fatal(err)
	}
	for _, body := range [][]byte{nil, bytes.Repeat([]byte("Guardian Vault sintético"), 100_000)} {
		var sealed, opened bytes.Buffer
		if err := run("seal", frame(key.Bytes(), body), &sealed); err != nil {
			t.Fatal(err)
		}
		if err := run("open", frame(key.Bytes(), sealed.Bytes()), &opened); err != nil {
			t.Fatal(err)
		}
		if !bytes.Equal(body, opened.Bytes()) {
			t.Fatal("round trip differed")
		}
		bad := append([]byte(nil), sealed.Bytes()...)
		bad[len(bad)-1] ^= 1
		if err := run("open", frame(key.Bytes(), bad), &opened); err == nil {
			t.Fatal("accepted damaged data")
		}
	}
}
