package report

import (
	"os"
	"testing"
)

func TestZZDumpFixtures(t *testing.T) {
	dir := "/tmp/nuncio-fixture"
	if err := os.MkdirAll(dir, 0o755); err != nil {
		t.Fatal(err)
	}
	base := sample()
	writeFixture(t, dir+"/sample-report.json", base, false)
	writeFixture(t, dir+"/sample-report.txt", base, true)
	dry := sample()
	dry.DryRun = true
	writeFixture(t, dir+"/dry-run-report.json", dry, false)
	writeFixture(t, dir+"/dry-run-report.txt", dry, true)
	unknown := sample()
	unknown.Lost = Lost{Complete: false, Missing: []string{"deadbeef", "cafebabe"}}
	writeFixture(t, dir+"/lost-unknown-report.json", unknown, false)
	writeFixture(t, dir+"/lost-unknown-report.txt", unknown, true)
}

func writeFixture(t *testing.T, path string, d Data, human bool) {
	t.Helper()
	f, err := os.Create(path)
	if err != nil {
		t.Fatal(err)
	}
	defer f.Close()
	if human {
		err = d.RenderHuman(f)
	} else {
		err = d.RenderJSON(f)
	}
	if err != nil {
		t.Fatal(err)
	}
}
