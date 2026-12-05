"""The cost and claims estimate is reproducible, sourced and matches its committed results."""
import csv
import unittest
from pathlib import Path

from edu.research.chole_risk_model import model

HERE = Path(model.__file__).resolve().parent


class RiskModel(unittest.TestCase):
    def test_multipliers_average_to_one_and_fall_with_score(self):
        mult = model.quartile_risk_multipliers(0.4, 0.44)
        self.assertAlmostEqual(sum(mult) / 4, 1.0, places=12)
        self.assertEqual(mult, sorted(mult, reverse=True))

    def test_no_transfer_or_no_skill_effect_means_no_difference(self):
        for rho, skill_or in ((0.0, 0.44), (0.4, 1.0)):
            for value in model.quartile_risk_multipliers(rho, skill_or):
                self.assertAlmostEqual(value, 1.0, places=12)

    def test_full_transfer_reproduces_the_published_ratio_between_quartiles(self):
        mult = model.quartile_risk_multipliers(1.0, 0.44)
        self.assertAlmostEqual(mult[3] / mult[0], 0.44, delta=0.01)

    def test_score_multiplier_agrees_with_the_quartile_multipliers(self):
        self.assertAlmostEqual(model.score_risk_multiplier(0.0, 0.0, 0.44), 1.0, places=12)
        zs = [model._NORMAL.inv_cdf((i + 0.5) / 4000) for i in range(4000)]
        mean = lambda part: sum(model.score_risk_multiplier(z, 0.4, 0.44) for z in part) / len(part)
        for n, expected in enumerate(model.quartile_risk_multipliers(0.4, 0.44)):
            self.assertAlmostEqual(mean(zs[n * 1000:(n + 1) * 1000]), expected, places=3)

    def test_every_input_names_a_source_or_is_marked_an_assumption(self):
        for name, (kind, low, high, source) in model.INPUTS.items():
            self.assertLess(low, high, name)
            self.assertTrue("http" in source or "[Assumption]" in source, name)

    def test_same_seed_gives_the_same_numbers(self):
        a = model.summarise(model.simulate(draws=2_000, seed=7)[1])
        b = model.summarise(model.simulate(draws=2_000, seed=7)[1])
        self.assertEqual(a, b)

    def test_committed_results_match_a_fresh_run(self):
        inputs, outputs = model.simulate()
        for name, fresh in (("results.csv", model.summarise(outputs)),
                            ("sensitivity.csv", model.sensitivity(inputs, outputs))):
            with open(HERE / name, newline="", encoding="utf-8") as f:
                saved = list(csv.DictReader(f))
            self.assertEqual(len(saved), len(fresh), name)
            for old, new in zip(saved, fresh):
                for key, value in new.items():
                    if isinstance(value, float):
                        self.assertAlmostEqual(float(old[key]), value, delta=0.011, msg=f"{name} {old}")
                    else:
                        self.assertEqual(old[key], value)

    def test_readme_carries_the_training_only_notice(self):
        text = (HERE / "README.md").read_text(encoding="utf-8")
        self.assertIn("Not for clinical use", text)
        self.assertIn("not a validated prediction", text)


if __name__ == "__main__":
    unittest.main()
