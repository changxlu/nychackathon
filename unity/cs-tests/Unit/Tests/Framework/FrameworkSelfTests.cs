// The framework's own checks: if these fail, no other result in this suite can be trusted.
using System;
using System.Collections.Generic;

namespace SurgSim.UnitTests
{
    public static class FrameworkSelfTests
    {
        static int _setUps;

        public static void SetUp() { _setUps++; }

        [Test]
        public static void SetUp_runs_before_each_test()
        {
            Check.True(_setUps >= 1, "SetUp ran before this test");
        }

        [Test]
        public static void Equal_passes_on_equal_values_and_fails_on_different_ones()
        {
            Check.Equal(3, 3, "3 equals 3");
            Check.Equal("a", "a", "strings compare by value");
            var ex = Check.Throws<CheckFailedException>(() => Check.Equal(3, 4, "three is four"), "Equal(3, 4) must fail");
            Check.Contains(ex.Message, "expected: 3", "the failure shows the expected value");
            Check.Contains(ex.Message, "actual:   4", "the failure shows the actual value");
        }

        [Test]
        public static void Near_uses_an_inclusive_tolerance_and_rejects_NaN()
        {
            Check.Near(1.0, 1.0005, 0.001, "inside tolerance");
            Check.Near(1.0, 1.001, 0.001, "exactly on the tolerance");
            Check.Throws<CheckFailedException>(() => Check.Near(1.0, 1.01, 0.001, "outside"), "outside tolerance must fail");
            Check.Throws<CheckFailedException>(() => Check.Near(1.0, double.NaN, 1e9, "nan"), "NaN must fail");
        }

        [Test]
        public static void SameSequence_compares_order_and_length()
        {
            Check.SameSequence(new[] { 1, 2, 3 }, new List<int> { 1, 2, 3 }, "same items, same order");
            Check.Throws<CheckFailedException>(() => Check.SameSequence(new[] { 1, 2 }, new[] { 2, 1 }, "order"), "order matters");
            Check.Throws<CheckFailedException>(() => Check.SameSequence(new[] { 1, 2 }, new[] { 1 }, "length"), "length matters");
        }

        [Test]
        public static void Throws_fails_when_nothing_or_the_wrong_thing_is_thrown()
        {
            Check.Throws<CheckFailedException>(() => Check.Throws<InvalidOperationException>(() => { }, "nothing"), "nothing thrown must fail");
            Check.Throws<CheckFailedException>(
                () => Check.Throws<InvalidOperationException>(() => { throw new ArgumentException("x"); }, "wrong type"),
                "a different exception type must fail");
            var ex = Check.Throws<ArgumentException>(() => { throw new ArgumentNullException("p"); }, "subclass is accepted");
            Check.True(ex is ArgumentNullException, "Throws returns the thrown exception");
        }

        [Test]
        public static void Show_quotes_strings_and_uses_invariant_numbers()
        {
            Check.Equal("\"a\\nb\"", Check.Show("a\nb"), "strings are quoted and escaped");
            Check.Equal("0.5", Check.Show(0.5), "doubles use a dot whatever the machine's language is");
            Check.Equal("null", Check.Show(null), "null is shown as null");
        }
    }
}
