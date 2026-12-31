import json
import os
import unittest
from pathlib import Path


@unittest.skipUnless(os.environ.get("TWR_GAME_DATA") and os.environ.get("TWR_TALK_MOD"), "needs the game data and the built mod")
class PersonalErrandsAreTheGivers(unittest.TestCase):
    """The Undertaker in Mongrel gave A Name for the Kingdom, and a Shinobi Guard paid and said "I won't forget this" (Meitou #3428, 2026-12-22)."""

    @classmethod
    def setUpClass(cls):
        import gamedb
        import meitou_target
        cls.recs = gamedb.GameDB(os.environ["TWR_GAME_DATA"], extra=[os.environ["TWR_TALK_MOD"]]).recs
        cls.code = meitou_target.JOB_GIVER_CODE
        codes = next(Path(os.environ["TWR_TALK_MOD"]).parent.rglob("lw_codes.json"))
        cls.codes = json.loads(codes.read_text(encoding="utf-8"))
        # Everything our helper is asked about, per dialogue: the job, and whether only the giver will do ("You have my coin").
        cls.asks, cls.others = {}, {}                     # others: "Another told me of it", said by anyone but the giver
        for r in cls.recs.values():
            for sid, value, *_ in r["ref"].get("conditions", []):
                if cls.recs.get(sid, {"int": {}})["int"].get("condition name") == cls.code:
                    other, value = value < -meitou_target.NOT_THE_GIVER, value + (meitou_target.NOT_THE_GIVER if value < -meitou_target.NOT_THE_GIVER else 0)
                    (cls.others if other else cls.asks).setdefault(r["name"], []).append((cls.jobs()[abs(value) - 1].removeprefix("Quest "), value < 0))

    @classmethod
    def jobs(cls):
        return cls.codes["jobGivers"]["jobs"]

    def dialogue(self, name):
        return next(r for r in self.recs.values() if r["type"] == 18 and r["name"] == name)

    def test_every_personal_errand_is_reported_to_its_giver(self):
        jobs = [j.removeprefix("Quest ") for j in self.jobs()]
        self.assertEqual(self.code, self.codes["jobGivers"]["code"])
        self.assertIn("de_name", jobs)
        # these only ask that the next step isn't the giver's own ("A worker will tell you", said by a worker: Meitou #3772)
        for job in ("qc_hive_drone", "iq_fog", "iq_inquisitor", "rc_dova_q"):
            jobs.remove(job)
            step = next(n for n in self.others if n.startswith(f"{job}_step2"))
            self.assertEqual([(job, True)], self.others[step])
            self.assertEqual(8, self.dialogue(step)["int"]["score bonus"])
        self.assertEqual(15, len(jobs))
        for job in jobs:
            self.assertEqual([(job, False)], self.asks.get(f"{job}_report"), job)

    def test_a_lost_parcel_is_replaced_by_its_giver(self):
        again = {f"{j.removeprefix('Quest ')}_again" for j in self.jobs()} & {r["name"] for r in self.recs.values() if r["type"] == 18}
        self.assertTrue(again)
        for name in again:
            self.assertEqual([(name.removesuffix("_again"), False)], self.asks.get(name), name)

    def test_the_extra_condition_does_not_put_a_report_ahead_of_the_others(self):
        # The game adds one to a dialogue's score for each condition it has. (Both have one more since a rival with a grudge pays for nothing.)
        plain = next(r for r in self.recs.values() if r["type"] == 18 and r["name"].endswith("_report") and r["name"] not in self.asks
                     and r["int"].get("score bonus") == 8)
        self.assertTrue(plain)
        for job in self.jobs():
            if f"{job.removeprefix('Quest ')}_report" not in self.asks:
                continue
            self.assertEqual(7, self.dialogue(f"{job.removeprefix('Quest ')}_report")["int"]["score bonus"])

    def test_only_the_giver_calls_the_parcel_theirs(self):
        for job in ("cr_tally", "cr_hide", "cr_page", "cr_coin", "cr_note"):
            self.assertEqual([(job, True)], self.asks.get(f"{job}_remind"), job)
            self.assertNotIn(f"{job}_remind_other", self.asks)
            self.assertEqual([(job, True)], self.others.get(f"{job}_remind_other"), job)
            self.assertTrue(self.dialogue(f"{job}_remind_other")["ref"].get("conditions"))

    def test_the_jobs_page_knows_who_pays(self):
        text = json.dumps(self.codes)
        self.assertEqual(len(self.jobs()) - 4, text.count('"giverPays": true'))


if __name__ == "__main__":
    unittest.main()
