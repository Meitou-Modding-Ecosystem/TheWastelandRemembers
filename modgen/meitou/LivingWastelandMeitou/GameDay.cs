using System;

namespace LivingWasteland.MeitouMod;

internal static class GameDay
{
    // Meitou's clock includes the starting day in total hours. A fresh game starts at hour 34, day 1.
    public static int FromHours(double hours) => (int)Math.Floor(hours / 24);
}
