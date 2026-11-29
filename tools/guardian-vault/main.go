// Guardian's local transport for the standard age v1 encryption format.
package main

import (
	"bufio"
	"encoding/binary"
	"errors"
	"io"
	"os"

	"filippo.io/age"
)

const passwordWorkFactor = 18

func main() {
	if len(os.Args) != 2 || run(os.Args[1], os.Stdin, os.Stdout) != nil {
		// Never report data, arguments from the pipe, paths, or derived keys.
		os.Exit(1)
	}
}

func run(op string, input io.Reader, output io.Writer) error {
	if op == "generate" {
		identity, err := age.GenerateX25519Identity()
		if err != nil {
			return err
		}
		_, err = io.WriteString(output, identity.String())
		return err
	}

	reader := bufio.NewReader(input)
	var size uint16
	if err := binary.Read(reader, binary.LittleEndian, &size); err != nil {
		return err
	}
	if size == 0 || size > 1024 {
		return errors.New("invalid secret size")
	}
	secret := make([]byte, size)
	defer clear(secret)
	if _, err := io.ReadFull(reader, secret); err != nil {
		return err
	}

	switch op {
	case "wrap":
		recipient, err := age.NewScryptRecipient(string(secret))
		if err != nil {
			return err
		}
		recipient.SetWorkFactor(passwordWorkFactor)
		return encrypt(reader, output, recipient)
	case "unwrap":
		identity, err := age.NewScryptIdentity(string(secret))
		if err != nil {
			return err
		}
		identity.SetMaxWorkFactor(passwordWorkFactor)
		return decrypt(reader, output, identity)
	case "seal", "open":
		identity, err := age.ParseX25519Identity(string(secret))
		if err != nil {
			return err
		}
		if op == "seal" {
			return encrypt(reader, output, identity.Recipient())
		}
		return decrypt(reader, output, identity)
	default:
		return errors.New("invalid operation")
	}
}

func encrypt(source io.Reader, target io.Writer, recipient age.Recipient) error {
	writer, err := age.Encrypt(target, recipient)
	if err != nil {
		return err
	}
	if _, err = io.Copy(writer, source); err != nil {
		return err
	}
	return writer.Close()
}

func decrypt(source io.Reader, target io.Writer, identity age.Identity) error {
	reader, err := age.Decrypt(source, identity)
	if err != nil {
		return err
	}
	// Reading to EOF authenticates the final chunk and rejects truncation.
	_, err = io.Copy(target, reader)
	return err
}
