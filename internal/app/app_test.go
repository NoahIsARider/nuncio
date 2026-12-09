package app

import (
	"context"
	"encoding/json"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"github.com/NoahIsARider/nuncio/internal/config"
	"github.com/NoahIsARider/nuncio/internal/gitx"
	"github.com/NoahIsARider/nuncio/internal/reconcile"
)

func gitOutput(t *testing.T, dir string, args ...string) (string, error) {
	t.Helper()
	cmd := exec.Command("git", args...)
	if dir != "" {
		cmd.Dir = dir
	}
	cmd.Env = append(os.Environ(),
		"GIT_TERMINAL_PROMPT=0",
		"GIT_AUTHOR_NAME=Test", "GIT_AUTHOR_EMAIL=test@example.com",
		"GIT_COMMITTER_NAME=Test", "GIT_COMMITTER_EMAIL=test@example.com",
	)
	out, err := cmd.CombinedOutput()
	return strings.TrimSpace(string(out)), err
}

func gitRun(t *testing.T, dir string, args ...string) string {
	t.Helper()
	out, err := gitOutput(t, dir, args...)
	if err != nil {
		t.Fatalf("git %s (in %s): %v\n%s", strings.Join(args, " "), dir, err, out)
	}
	return out
}

func makeWritable(root string) {
	_ = filepath.Walk(root, func(path string, info os.FileInfo, err error) error {
		if err == nil && info != nil && !info.IsDir() {
			_ = os.Chmod(path, 0o666)
		}
		return nil
	})
}

func writeFile(t *testing.T, path, content string) {
	t.Helper()
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(path, []byte(content), 0o644); err != nil {
		t.Fatal(err)
	}
}

type fixture struct {
	root  string
	work  string
	bare  map[string]string // platform -> bare path
	cfg   *config.Config
	clock int64
}

func newFixture(t *testing.T) *fixture {
	t.Helper()
	root := t.TempDir()
	t.Cleanup(func() { makeWritable(root) })
	f := &fixture{root: root, work: filepath.Join(root, "work"), bare: map[string]string{}}
	for _, platform := range []string{"a", "b"} {
		bare := filepath.Join(root, platform, "alice", "example.git")
		if err := os.MkdirAll(filepath.Dir(bare), 0o755); err != nil {
			t.Fatal(err)
		}
		gitRun(t, "", "init", "--bare", "--quiet", bare)
		f.bare[platform] = bare
	}
	gitRun(t, "", "init", "-b", "main", f.work)
	writeFile(t, filepath.Join(f.work, "README.md"), "one\n")
	gitRun(t, f.work, "add", ".")
	gitRun(t, f.work, "commit", "-m", "one")
	gitRun(t, f.work, "remote", "add", "origin", gitx.FileURL(f.bare["a"]))
	gitRun(t, f.work, "push", "origin", "main")

	platforms := []string{"a", "b"}
	none, park, ignore := config.AuthorityNone, config.DivergencePark, config.DeleteIgnore
	yes := true
	defaultPolicy := "default"
	f.cfg = &config.Config{
		Version: 1,
		State: config.State{
			Path:  filepath.Join(root, "state.db"),
			Cache: filepath.Join(root, "repos"),
		},
		Daemon:   config.Daemon{Listen: "", Interval: "1h", Concurrency: 2, DryRun: false},
		Identity: config.Identity{Name: "nuncio", Email: "nuncio@localhost"},
		Platforms: map[string]config.Platform{
			"a": {Kind: "git", Git: gitx.FileURL(filepath.Join(root, "a"))},
			"b": {Kind: "git", Git: gitx.FileURL(filepath.Join(root, "b"))},
		},
		Policy: map[string]config.Policy{
			"default": {
				Platforms: &platforms, Authority: &none, OnDivergence: &park,
				OnDelete: &ignore, Snapshot: &yes, Verify: &yes,
			},
		},
		Repos: map[string]config.Repo{
			"alice/example": {Policy: &defaultPolicy},
		},
	}
	f.cfg.ApplyDefaults()
	if err := f.cfg.Validate(); err != nil {
		t.Fatalf("config: %v", err)
	}
	return f
}

func (f *fixture) open(t *testing.T) *App {
	t.Helper()
	a, err := Open(context.Background(), f.cfg, Options{
		Now: func() time.Time {
			f.clock += 60
			return time.Unix(f.clock, 0)
		},
	})
	if err != nil {
		t.Fatalf("open app: %v", err)
	}
	t.Cleanup(func() { a.Close() })
	return a
}

func (f *fixture) tip(t *testing.T, platform, ref string) string {
	t.Helper()
	out, err := gitOutput(t, "", "--git-dir", f.bare[platform], "rev-parse", ref)
	if err != nil {
		return ""
	}
	return out
}

func countActions(run *Run, kind reconcile.ActionKind) int {
	n := 0
	for _, action := range run.Plan.Actions {
		if action.Kind == kind {
			n++
		}
	}
	return n
}

func TestSyncFastForwardAndVerify(t *testing.T) {
	f := newFixture(t)
	a := f.open(t)
	ctx := context.Background()

	run, err := a.Sync(ctx, "alice/example", false)
	if err != nil {
		t.Fatalf("sync: %v", err)
	}
	if got := countActions(run, reconcile.ActionPush); got != 1 {
		t.Fatalf("push actions = %d, want 1\n%+v", got, run.Plan.Actions)
	}
	ta, tb := f.tip(t, "a", "refs/heads/main"), f.tip(t, "b", "refs/heads/main")
	if ta == "" || ta != tb {
		t.Fatalf("tips diverged after sync: a=%s b=%s", ta, tb)
	}
	if !run.Lost.Complete || run.Lost.Count != 0 {
		t.Fatalf("lost = %+v, want complete 0", run.Lost)
	}
	if run.Findings() != 0 {
		t.Fatalf("findings = %d, want 0", run.Findings())
	}

	// A second run must be idempotent: no push, no journal surprise.
	again, err := a.Sync(ctx, "alice/example", false)
	if err != nil {
		t.Fatalf("second sync: %v", err)
	}
	if got := countActions(again, reconcile.ActionPush); got != 0 {
		t.Fatalf("second sync emitted %d pushes", got)
	}
	if !again.Lost.Complete || again.Lost.Count != 0 {
		t.Fatalf("second lost = %+v", again.Lost)
	}

	report, err := a.Store.LatestReport(ctx, mustRepoID(t, a, "alice/example"))
	if err != nil {
		t.Fatalf("latest report: %v", err)
	}
	if !strings.Contains(report.JSON, `"lost_commits": 0`) {
		t.Fatalf("report JSON does not prove zero lost: %s", report.JSON)
	}
}

func TestSyncDryRunMutatesNothing(t *testing.T) {
	f := newFixture(t)
	a := f.open(t)
	ctx := context.Background()

	run, err := a.Sync(ctx, "alice/example", true)
	if err != nil {
		t.Fatalf("dry sync: %v", err)
	}
	if countActions(run, reconcile.ActionPush) != 1 {
		t.Fatalf("dry run should still plan one push: %+v", run.Plan.Actions)
	}
	if got := f.tip(t, "b", "refs/heads/main"); got != "" {
		t.Fatalf("dry run pushed to b: %s", got)
	}
	if !run.Lost.Complete || run.Lost.Count != 0 {
		t.Fatalf("lost = %+v", run.Lost)
	}
}

func TestDivergenceParkedWithSnapshotsAndZeroLost(t *testing.T) {
	f := newFixture(t)
	a := f.open(t)
	ctx := context.Background()
	if _, err := a.Sync(ctx, "alice/example", false); err != nil {
		t.Fatalf("initial sync: %v", err)
	}

	// Rewrite main on a to an unrelated root commit and force it. b still holds
	// the old tip, so this is a true divergence.
	gitRun(t, f.work, "checkout", "--orphan", "rewrite")
	gitRun(t, f.work, "rm", "-rf", ".")
	writeFile(t, filepath.Join(f.work, "OTHER.md"), "other\n")
	gitRun(t, f.work, "add", ".")
	gitRun(t, f.work, "commit", "-m", "other-root")
	gitRun(t, f.work, "push", "--force", "origin", "HEAD:main")

	run, err := a.Sync(ctx, "alice/example", false)
	if err != nil {
		t.Fatalf("sync: %v", err)
	}
	if len(run.Plan.Results) != 1 {
		t.Fatalf("results = %d", len(run.Plan.Results))
	}
	res := run.Plan.Results[0]
	if res.Class != reconcile.ClassDivergence {
		t.Fatalf("class = %s, want divergence", res.Class)
	}
	if got := countActions(run, reconcile.ActionForcePush); got != 0 {
		t.Fatalf("park emitted %d force pushes", got)
	}
	if got := countActions(run, reconcile.ActionSnapshot); got != 2 {
		t.Fatalf("snapshots = %d, want 2 (one per divergent tip)", got)
	}
	if !run.Lost.Complete || run.Lost.Count != 0 {
		t.Fatalf("lost = %+v, want complete 0 proof", run.Lost)
	}

	for _, platform := range []string{"a", "b"} {
		out := gitRun(t, "", "--git-dir", f.bare[platform], "for-each-ref", "refs/nuncio/snapshot/")
		if !strings.Contains(out, "refs/nuncio/snapshot/main/") {
			t.Fatalf("%s has no snapshot ref:\n%s", platform, out)
		}
	}
}

func TestSnapshotCreateAndRestore(t *testing.T) {
	f := newFixture(t)
	a := f.open(t)
	ctx := context.Background()
	if _, err := a.Sync(ctx, "alice/example", false); err != nil {
		t.Fatalf("sync: %v", err)
	}
	first := f.tip(t, "a", "refs/heads/main")

	snap, err := a.SnapshotCreate(ctx, "alice/example", "refs/heads/main", "a")
	if err != nil {
		t.Fatalf("snapshot create: %v", err)
	}
	if snap.SHA != first {
		t.Fatalf("snapshot sha = %s, want %s", snap.SHA, first)
	}

	// Advance both forges, then restore a to the snapshot.
	writeFile(t, filepath.Join(f.work, "README.md"), "two\n")
	gitRun(t, f.work, "add", ".")
	gitRun(t, f.work, "commit", "-m", "two")
	gitRun(t, f.work, "push", "origin", "main")
	gitRun(t, f.work, "push", gitx.FileURL(f.bare["b"]), "main")
	second := f.tip(t, "a", "refs/heads/main")
	if second == first {
		t.Fatal("second commit did not land")
	}

	if err := a.SnapshotRestore(ctx, "alice/example", snap.Tag, "refs/heads/main", "a"); err != nil {
		t.Fatalf("restore: %v", err)
	}
	if got := f.tip(t, "a", "refs/heads/main"); got != first {
		t.Fatalf("restored tip = %s, want %s", got, first)
	}
	snaps, err := a.SnapshotList(ctx, "alice/example")
	if err != nil {
		t.Fatalf("snapshot list: %v", err)
	}
	// The restore snapshotted the tip it replaced, so the "lost" tip is kept.
	found := false
	for _, s := range snaps {
		if s.SHA == second && s.Platform == "a" {
			found = true
		}
	}
	if !found {
		t.Fatalf("restore did not preserve the tip it overwrote: %+v", snaps)
	}
}

func TestLostRefusesToClaimZeroWhenObjectsAreMissing(t *testing.T) {
	f := newFixture(t)
	a := f.open(t)
	ctx := context.Background()
	if _, err := a.Sync(ctx, "alice/example", false); err != nil {
		t.Fatalf("sync: %v", err)
	}
	repoID := mustRepoID(t, a, "alice/example")
	// Inject a SHA that no local object can satisfy, as a corrupted or pruned
	// cache would look.
	if err := a.Store.RecordObservation(ctx, repoID, "refs/heads/ghost", "a", strings.Repeat("ab", 20), true, 1, ""); err != nil {
		t.Fatal(err)
	}
	lost, _, _, err := a.Lost(ctx, "alice/example")
	if err != nil {
		t.Fatalf("lost: %v", err)
	}
	if lost.Complete {
		t.Fatalf("lost claimed a complete answer with a missing object: %+v", lost)
	}
	if len(lost.Missing) == 0 {
		t.Fatal("lost did not name the missing object")
	}
}

func mustRepoID(t *testing.T, a *App, slug string) int64 {
	t.Helper()
	row, err := a.Store.GetRepo(context.Background(), slug)
	if err != nil {
		t.Fatalf("get repo: %v", err)
	}
	return row.ID
}

func TestSyncRecoveryAfterUnavailableRemote(t *testing.T) {
	f := newFixture(t)
	ctx := context.Background()
	a := f.open(t)
	offline := f.bare["b"] + ".offline"
	if err := os.Rename(f.bare["b"], offline); err != nil {
		t.Fatal(err)
	}
	failed, err := a.Sync(ctx, "alice/example", false)
	if err != nil {
		t.Fatal(err)
	}
	if _, missing := failed.Unknown["b"]; !missing || !failed.Operational() || countActions(failed, reconcile.ActionPush) != 0 {
		t.Fatalf("unavailable remote should be reported without a push: %+v", failed)
	}
	if err := os.Rename(offline, f.bare["b"]); err != nil {
		t.Fatal(err)
	}
	assertSyncRecovery(t, f, ctx, "a", "b")
}

func TestSyncRecoveryAfterPartialPush(t *testing.T) {
	f := newFixture(t)
	f.bare["c"] = filepath.Join(f.root, "c", "alice", "example.git")
	if err := os.MkdirAll(filepath.Dir(f.bare["c"]), 0o755); err != nil {
		t.Fatal(err)
	}
	gitRun(t, "", "init", "--bare", "--quiet", f.bare["c"])
	f.cfg.Platforms["c"] = config.Platform{Kind: "git", Git: gitx.FileURL(filepath.Join(f.root, "c"))}
	policy := f.cfg.Policy["default"]
	platforms := []string{"a", "b", "c"}
	policy.Platforms = &platforms
	f.cfg.Policy["default"] = policy

	hook := filepath.Join(f.bare["c"], "hooks", "pre-receive")
	if err := os.WriteFile(hook, []byte("#!/bin/sh\nexit 1\n"), 0o755); err != nil {
		t.Fatal(err)
	}
	ctx := context.Background()
	a := f.open(t)
	failed, err := a.Sync(ctx, "alice/example", false)
	if err == nil || failed == nil {
		t.Fatalf("expected partial sync and push error, got run=%+v err=%v", failed, err)
	}
	if want := f.tip(t, "a", "refs/heads/main"); want == "" ||
		f.tip(t, "b", "refs/heads/main") != want || f.tip(t, "c", "refs/heads/main") != "" {
		t.Fatalf("expected a partial push: %+v", failed.Outcomes)
	}
	if err := os.Remove(hook); err != nil {
		t.Fatal(err)
	}
	// Closing and reopening the application exercises persisted state on retry.
	if err := a.Close(); err != nil {
		t.Fatal(err)
	}
	assertSyncRecovery(t, f, ctx, "a", "b", "c")
}

func assertSyncRecovery(t *testing.T, f *fixture, ctx context.Context, platforms ...string) {
	t.Helper()
	a := f.open(t)
	recovered, err := a.Sync(ctx, "alice/example", false)
	if err != nil {
		t.Fatal(err)
	}
	if recovered.Operational() || !recovered.Lost.Complete || recovered.Lost.Count != 0 {
		t.Fatalf("recovery did not verify all commits: %+v", recovered)
	}
	want := f.tip(t, platforms[0], "refs/heads/main")
	for _, platform := range platforms {
		if got := f.tip(t, platform, "refs/heads/main"); got != want || got == "" {
			t.Fatalf("%s main = %s, want %s", platform, got, want)
		}
	}
	again, err := a.Sync(ctx, "alice/example", false)
	if err != nil {
		t.Fatal(err)
	}
	if countActions(again, reconcile.ActionPush) != 0 || !again.Lost.Complete || again.Lost.Count != 0 {
		t.Fatalf("repeated sync was not idempotent: %+v", again)
	}
}

// TestSyncInterruptionWorker is launched by the test below so the parent can
// stop a real sync process while it is waiting on a remote.
func TestSyncInterruptionWorker(t *testing.T) {
	configPath := os.Getenv("NUNCIO_TEST_INTERRUPTION_CONFIG")
	if configPath == "" {
		return
	}
	raw, err := os.ReadFile(configPath)
	if err != nil {
		t.Fatal(err)
	}
	var cfg config.Config
	if err := json.Unmarshal(raw, &cfg); err != nil {
		t.Fatal(err)
	}
	t.Setenv("NUNCIO_TEST_SYNC_PID", fmt.Sprint(os.Getpid()))
	ctx := context.Background()
	a, err := Open(ctx, &cfg, Options{})
	if err != nil {
		t.Fatal(err)
	}
	defer a.Close()
	if _, err := a.Sync(ctx, "alice/example", false); err != nil {
		t.Fatal(err)
	}
}

func TestSyncRecoveryAfterProcessInterruption(t *testing.T) {
	f := newFixture(t)
	configPath := filepath.Join(f.root, "config.json")
	raw, err := json.Marshal(f.cfg)
	if err != nil {
		t.Fatal(err)
	}
	writeFile(t, configPath, string(raw))
	marker := filepath.Join(f.root, "receiving")
	hook := filepath.Join(f.bare["b"], "hooks", "pre-receive")
	script := "#!/bin/sh\ntouch \"$NUNCIO_TEST_RECEIVING\"\nwhile kill -0 \"$NUNCIO_TEST_SYNC_PID\" 2>/dev/null; do sleep 0.1; done\nexit 1\n"
	if err := os.WriteFile(hook, []byte(script), 0o755); err != nil {
		t.Fatal(err)
	}

	ctx, cancel := context.WithTimeout(context.Background(), 15*time.Second)
	defer cancel()
	worker := exec.CommandContext(ctx, os.Args[0], "-test.run=^TestSyncInterruptionWorker$")
	worker.Env = append(os.Environ(), "NUNCIO_TEST_INTERRUPTION_CONFIG="+configPath,
		"NUNCIO_TEST_RECEIVING="+marker)
	// Use a file directly so descendants cannot hold a pipe open after the
	// worker exits.
	log, err := os.Create(filepath.Join(f.root, "worker.log"))
	if err != nil {
		t.Fatal(err)
	}
	defer log.Close()
	worker.Stdout, worker.Stderr = log, log
	if err := worker.Start(); err != nil {
		t.Fatal(err)
	}
	workerDone := false
	defer func() {
		if !workerDone {
			_ = worker.Process.Kill()
			_ = worker.Wait()
		}
	}()
	for {
		if _, err := os.Stat(marker); err == nil {
			break
		}
		select {
		case <-ctx.Done():
			output, _ := os.ReadFile(log.Name())
			t.Fatalf("worker never reached receiver: %v\n%s", ctx.Err(), output)
		case <-time.After(20 * time.Millisecond):
		}
	}
	if err := worker.Process.Kill(); err != nil {
		t.Fatal(err)
	}
	_ = worker.Wait()
	workerDone = true
	if got := f.tip(t, "b", "refs/heads/main"); got != "" {
		t.Fatalf("interrupted receive unexpectedly advanced main: %s", got)
	}
	if err := os.Remove(hook); err != nil {
		t.Fatal(err)
	}
	assertSyncRecovery(t, f, context.Background(), "a", "b")
}
