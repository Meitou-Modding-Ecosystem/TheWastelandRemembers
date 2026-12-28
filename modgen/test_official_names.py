"""Our translated lines name places the way Kenshi's own translation does (test bench, 2026-12-27: a Spanish line said "Mongrel", the map "Chuchox")."""
import json
import unittest

import official_names as names

GLOSSARY = json.load(open(names.NAMES, encoding="utf-8"))


class OfficialNamesTests(unittest.TestCase):
    def fix(self, lang, english, text):
        return names.fix(lang, english, text, GLOSSARY[lang])

    def test_a_town_gets_the_maps_name(self):
        self.assertEqual(self.fix("es_ES", "Dead in Mongrel.", "Muerto en Mongrel."), "Muerto en Chuchox.")

    def test_only_where_the_english_names_it(self):
        self.assertEqual(self.fix("es_ES", "A stack of hides.", "Stack de pieles."), "Stack de pieles.")

    def test_a_second_pass_changes_nothing(self):
        once = self.fix("zh_CN", "In Stack.", "在斯塔克。")
        self.assertEqual(once, "在斯塔克镇。")
        self.assertEqual(self.fix("zh_CN", "In Stack.", once), once)

    def test_the_article_follows_the_new_name(self):
        self.assertEqual(self.fix("fr_FR", "Out of Tengu's Vault.", "Sortir de la Chambre Forte de Tengu."), "Sortir du Cachot de Tengu.")
        self.assertEqual(self.fix("de_DE", "In the Hook", "In The Hook"), "Im Haken")

    def test_russian_endings_and_korean_particles(self):
        self.assertEqual(self.fix("ru_RU", "A bar in Mongrel.", "Бар в Монгреле."), "Бар в Безродном.")
        self.assertEqual(self.fix("ru_RU", "To Stack.", "Идём в Стак."), "Идём в Стопку.")
        self.assertEqual(self.fix("ko_KR", "The Hub will do.", "허브는 괜찮아."), "중심지는 괜찮아.")

    def test_a_name_that_starts_or_ends_another_way_keeps_its_grammar(self):
        spring, chosen = GLOSSARY["fr_FR"]["Spring"][0], GLOSSARY["ko_KR"]["Kral's Chosen"][0]
        self.assertEqual(self.fix("fr_FR", "The road to Spring.", f"La route de {spring}."), "La route d'Envol.")
        self.assertEqual(self.fix("ko_KR", "Kral's Chosen.", f"{chosen}이야."), "크랄의 결사대야.")

    def test_every_shipped_line_uses_them(self):
        for lang, glossary in GLOSSARY.items():
            lines = json.load(open(names.LINES % lang, encoding="utf-8"))
            wrong = [k for k, v in lines.items() if names.fix(lang, k, v, glossary) != v]
            self.assertEqual(wrong[:5], [], f"{lang}: run official_names.py apply")


if __name__ == "__main__":
    unittest.main()
