package report

import (
	"bytes"
	"os"
	"testing"
)

// TestDotNetGoldenFixtures pins the exact JSON and human output that the .NET
// packages Nuncio.Report and Nuncio.Tool consume. The fixtures are copied from
// sample() in report_test.go, so any change to the Go schema or table renderer
// turns this test red before it can drift into the .NET side.
func TestDotNetGoldenFixtures(t *testing.T) {
	data := sample()

	var json bytes.Buffer
	if err := data.RenderJSON(&json); err != nil {
		t.Fatal(err)
	}
	assertGolden(t, "testdata/dotnet-sample-report.json", json.Bytes())

	var human bytes.Buffer
	if err := data.RenderHuman(&human); err != nil {
		t.Fatal(err)
	}
	assertGolden(t, "testdata/dotnet-sample-report.txt", human.Bytes())
}

func assertGolden(t *testing.T, path string, got []byte) {
	t.Helper()
	want, err := os.ReadFile(path)
	if err != nil {
		t.Fatalf("%s: %v (regenerate it from sample())", path, err)
	}
	if !bytes.Equal(got, want) {
		t.Errorf("%s is stale; regenerate it from sample()\n--- want ---\n%s\n--- got ---\n%s", path, want, got)
	}
}
