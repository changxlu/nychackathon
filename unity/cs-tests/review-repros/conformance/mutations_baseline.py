"""Family `baseline`: files nobody changed. Every consumer must accept every row here.

A reject in this family is a finding about a tool or a sample, not about a mutation.
It also proves the harness can run each consumer before any other family is trusted.
"""
import conformance_base as cb

C2 = "AGENTS.md section 3, Contract 2 (telemetry); 2.3 names and closed event list; 2.4 time"


def sample_file(base):
    # base is exactly the lines of unity/tools/samples/s_sample_peg.jsonl; return the file's own bytes
    # so the row covers the bytes on disk, not a re-join of them.
    return cb.load_baseline_bytes()


def generated(base):
    return cb.load_generated(seed=1, mode="practice")


def generated_assessed(base):
    return cb.load_generated(seed=7, mode="assessed", session_id="s_gen_assessed")


def unity_recording(base):
    return cb.read_bytes(cb.recording_path())


def c_fake_practice(base):
    return cb.read_bytes(cb.scorer_file("sessions/fake_peg.jsonl"))


def c_fake_assessed(base):
    return cb.read_bytes(cb.scorer_file("sessions/fake_peg_assessed.jsonl"))


MUTATIONS = [
    {
        "id": "baseline.sample_file",
        "family": "baseline",
        "description": "unity/tools/samples/s_sample_peg.jsonl, byte for byte. The file every other family mutates.",
        "contract_ref": C2,
        "expect": "valid",
        "make": sample_file,
    },
    {
        "id": "baseline.generated",
        "family": "baseline",
        "description": "Fresh output of unity/tools/gen_peg_session.py generate_lines(seed=1, mode='practice').",
        "contract_ref": C2,
        "expect": "valid",
        "make": generated,
    },
    {
        "id": "baseline.generated_assessed",
        "family": "baseline",
        "description": "gen_peg_session.py generate_lines(seed=7, mode='assessed'): no overlay_answer, one talk_start/talk_end.",
        "contract_ref": C2 + "; Contract 4 (assessed mode: no quiz cards)",
        "expect": "valid",
        "make": generated_assessed,
    },
    {
        "id": "baseline.unity_recording",
        "family": "baseline",
        "description": "unity/tools/samples/s_20261205_040314.jsonl, byte for byte: what the Unity build wrote in Play mode.",
        "contract_ref": C2,
        "expect": "valid",
        "make": unity_recording,
    },
    {
        "id": "baseline.c_fake_practice",
        "family": "baseline",
        "description": "<scorer-root>/sessions/fake_peg.jsonl, byte for byte, scored with C's overlay log as C's README runs it.",
        "contract_ref": C2 + "; Contract 4 (overlay_answer)",
        "expect": "valid",
        "make": c_fake_practice,
        "args": {"c_scorer": ["--overlay-log", "{scorer_root}/edu/fixtures/fake_peg.overlay.jsonl"]},
    },
    {
        "id": "baseline.c_fake_assessed",
        "family": "baseline",
        "description": "<scorer-root>/sessions/fake_peg_assessed.jsonl, byte for byte, with C's (empty) overlay log.",
        "contract_ref": C2 + "; Contract 4 (assessed mode)",
        "expect": "valid",
        "make": c_fake_assessed,
        "args": {"c_scorer": ["--overlay-log", "{scorer_root}/edu/fixtures/fake_peg_assessed.overlay.jsonl"]},
    },
]
