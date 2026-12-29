using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Compiler.Diagnostics.DiagnosticDescriptors;
using static Silk.Testing.ProgramRunner;
using BindingFlags = System.Reflection.BindingFlags;

namespace Silk.Integration.Tests;

/// <summary>
/// Compiles and runs every program under <c>fixtures/</c> through the harness. Each fixture
/// either runs and prints the output pinned in <see cref="RunningFixtures"/>, or fails with
/// exactly the diagnostics pinned in <see cref="FailingFixtures"/>; a fixture in neither
/// table fails <see cref="EveryFixture_RunsOrFailsUnderTest"/>.
/// </summary>
public sealed class CompilationTests
{
    private static readonly string FixturesDirectory = Path.Combine(AppContext.BaseDirectory, "fixtures");

    /// <summary>
    /// Fixtures that compile, with the exact output each prints when run.
    /// </summary>
    public static TheoryData<string, string> RunningFixtures { get; } = new()
    {
        // Objects are shared by the variables, parameters and properties that hold them.
        { "class-equality.silk", "true false true true\nShop.Cart\nShop.Cart, Shop.Cart\nShop.Cart\ntwo apples true\nfirst second none\nfalse true false\n" },
        {
            "class-inheritance.silk",
            """
            1 Cleo: 121 (started with 110 at 10%)
            true
            account 1 Cleo: 5
            account 2 Ann and Bob: 42
            2: #1 opened
            #2 closed
            done
            7 too little

            """
        },
        { "class-initialization.silk", "planned Monday\nMonday is free\n0 hours, busy: false\nplanned Friday\nFriday is busy\n90 from seconds\n65 from minutes\n45 from text\n7200 from text\ncounted 20\n" },
        { "class-properties.silk", "hall on floor 0: 5, changed 3 times\n20 68\nwarm\n21\nattic on floor 2\n" },
        { "classes.silk", "Ann: 30\nBob: 5\ntotal 35\nAnn sent 10 to Bob\nAnn: 20, Bob: 15\nAnn is the richest\nAnn: 21\n2\n" },
        // The done-when program of V4: `Math` needs no import, and the import makes `StringBuilder` available.
        { "consuming-dotnet.silk", "max=7\n3\n" },
        {
            "constructor-delegation.silk",
            """
            next id
            welcome, Ann
            Ann is 0
            next id
            Bob is 30
            next id
            a child is 7
            made 250 EUR
            250 EUR
            made -1 USD
            -1 USD

            """
        },
        // Each range bound and `when` subject is evaluated once, in source order.
        {
            "control-flow.silk",
            """
            eval start
            eval end
            eval subject
            eval lo
            eval hi
            small 2
            eval subject
            eval lo
            eval hi
            medium
            eval subject
            eval lo
            eval hi
            odd, even, large

            """
        },
        {
            "dotnet-conversions.silk",
            """
            Int32 42
            String text
            DayOfWeek Monday
            Boolean True
            true
            3 3 0
            3
            Double 1.5, String one, Int32 2
            5
            true
            5 5 true
            Friday1

            """
        },
        {
            "dotnet-equality.silk",
            """
            true
            true
            false
            true
            false
            true
            true
            true
            false
            weekday
            one, a letter, nothing, something
            true

            """
        },
        {
            "dotnet-members.silk",
            """
            3 2 1 100 h
            found
            3
            9
            true
            2147483647
            18446744073709551615
            true
            1
            2
            abc.Length
            3
            5

            """
        },
        { "dotnet-flow.silk", "5\n12 -1\n4 -1\nbi\n7 0\n3 1\n" },
        { "dotnet-indexers.silk", "b\n2 JEllo\n3 words, the longest is 'three'\n1 one!-one!-two\n1 1\n" },
        { "dotnet-names.silk", "5\nbuilt\n3\n2\na full name\ntrue\n3\ntrue\n10\n" },
        { "dotnet-nullability.silk", "true null\nnull\nbroken engine 6\nhttps://example.com\ntrue\nfalse\n42\nfalse\ntrue true false\nab\n3\ntrue\n" },
        { "dotnet-objects.silk", "a1true!\n0042\naaa\n2024\n2 1\n1 1\n00000000-0000-0000-0000-000000000000\nTrue\nhello, world\n" },
        { "dotnet-overloads.silk", "7 7 2 4\n02:00:00\n200\n5\n7\ntext1\n7\n8\n" },
        { "dotnet-references.silk", "5\n0\n3 remainder 1\n7 7\n12\n8\n1 41\n" },
        { "dotnet-structs.silk", "1\n2 1\n0\n2\n{X=10,Y=12}\n{X=3,Y=4} {X=4,Y=4}\n" },
        {
            "dotnet-text.silk",
            """
            Monday
            01/15/2024 00:00:00
            price: 9.5
            a1
            true
            <Monday><2.5><false><text><a1>
            c
            01/15/2024 00:00:00
            last
            True

            """
        },
        { "escaped-identifiers.silk", "1\n$class 1\n3\n3\n7\n4\n6\n5\n" },
        {
            "explicit-members.silk",
            """
            reader: line 1, line 2
            next is 3, 3, title x 2
            42
            LOUD: LINE!, LINE!
            next is 1, LOUD, 1
            Pair(A=1, B=2, Size=2) 2, Pair(A=3, B=5, Size=2) 3 by 5, 8
            silent: ..., ...
            silent: something, something

            """
        },
        { "functions.silk", "Hi\n" },
        { "hello-world.silk", "Hello, World!\n" },
        {
            "implicit-members.silk",
            """
            day Friday
            name ''
            true
            false
            true
            8
            00000000-0000-0000-0000-000000000000 1.2
            Int 2147483647
            Double NaN
            Tuesday
            Wednesday
            Friday
            Saturday
            Sunday
            Sunday Saturday
            none one some all
            Shift(Day=Monday, Hours=8)
            Shift(Day=Friday, Hours=6)
            Sunday

            """
        },
        { "imports.silk", "5\na1!\nfr-FR   a\n2024\n" },
        {
            "interface-defaults.silk",
            """
            false true 0
            7 Ann (70%) Ann (70%)...|. Ann (70%).|.
            true false
            leftright leftright leftright<both>!
            base

            """
        },
        {
            "interfaces.silk",
            """
            circle: 3, doubled 12
            tile: 4, doubled 16
            tile of 4
            sold 1
            45
            sold 2
            41
            2
            true, tile for 45, label
            label
            tile for 23

            """
        },
        // A line starting with '.' continues the expression, and 'else ->' starts a 'when' entry.
        { "line-continuation.silk", "42\n7\nstatement\n4\n5\n6\nONE\ntwo\nother\n" },
        // More locals than the ldloc.0 to ldloc.3 opcodes reach.
        { "many-locals.silk", "e\n6\na\n" },
        // A call runs the override of the object's own class.
        {
            "method-overrides.silk",
            """
            Buddy says Woof! Buddy II says Woof!
            Buddy eats 50 g, Buddy wolfs down a bone, Buddy is excited
            Rex says Woof! Rex II says Woof!
            Rex eats 50 g, Rex wolfs down a bone, Rex is excited
            Bit says Yip! Bit Jr. says Yip!
            Bit eats 50 g, Bit wolfs down a bone, Bit is excited
            Woof! Woof!
            Sam Jr. plays
            ticket #7
            ticket #7, ticket #7, ticket #7
            7
            ticket #7ticket #7

            """
        },
        { "nested-structs.silk", "3 9 (6, 3) to (4, 10)\nedge: (-100, 3) to (107, 113)\n(6, 3) to (4, 10), then (4, 10) to (14, 20)\n" },
        {
            "nested-types.silk",
            """
            lunch starts with water
            2x soup: Price(Cents=900)
            soup is on no menu of its own
            dish of the day: true
            Price(Text=free) Cafe.Orders.Menu+Dish+Portion

            """
        },
        // '=' for equal and '!' for different: null with null, null with a value, a value with null, and two values.
        {
            "nullable-equality.silk",
            """
            Int? =!!=!!
            Long?, Int !=!
            Long?, Int? =!!=!
            Bool? =!!=!
            Bool?, true !=!
            Char? =!!=!
            Double? =!!=!!
            String? =!!=!
            Point? =!!=!
            DayOfWeek? =!!=!
            Guid? =!!=!
            Version? =!!=!
            Name? =!!=!
            Shape? =!!=!
            Any? =!!=!
            Any?, Int? =!!=!
            === =!!=!
            true false true true false true false
            false true true false true true
            true false false
            left
            right
            false
            left
            right
            false
            only
            true
            left
            right
            true
            only
            true
            only
            true
            3
            null
            Monday
            11

            """
        },
        // The number after each text is the sum of what ran since the last one.
        {
            "skipped-code.silk",
            """
            16 16
            11 10
            null 0
            null 101
            1
            11
            21
            31
            loop 64
            while 2
            assignments 0
            b null 1
            x 3 ab 3
            true 0
            4321 4321 4006
            111 222 5

            """
        },
        // A tested variable has the proved type in the branches and in the rest of the condition.
        {
            "smart-casts.silk",
            """
            BOB <none>
            ab 2 a String ab! true
            AB
            true false 2
            2
            x 1 x String x! false
            X
            false false 1
            -2
            no text: null
            null
            false true -1
            -2
            6 5 5 6 -5 Int 2.5 true true
            last 4
            some
            5 5 true 5
            2 1 1 2 -1 Int 0.5 false false
            last 0
            one
            1 1 true 1
            no number
            say 2
            say 3
            Int 6 Int, String 3 String, other a, yes, Tile Tile(Side=3) Tile(Side=4) 13 9 Shape
            day true Friday, Dog 3 woof 1, Animal ..., Double? 2.5, Double? 0.5
            2 4 4 true Tile(Side=9)
            Tile(Side=3) 3
            9 true Shape
            dog 4 dog 4 dog 4 2 5 12
            7 1
            shape 4
            Any?
            true
            dog 7 dog 7 dog 7 2 8 15
            node 1
            node 2
            node 3
            3 4
            4
            4
            LATE
            -1
            NONE
            true true false false false
            true true false false
            true false true false

            """
        },
        // The entries of a 'when' take null, cover a 'Bool?', and prove a type for the entries after them.
        {
            "when-null.silk",
            """
            null
            String: HI
            Int: 6
            Unknown
            null letter other 4
            find
            none
            find
            small
            find
            special
            find
            special
            find
            other
            1 2 3 3 4
            1 3 4 77
            1 2 3
            true false null
            1 0 -1
            Monday no day day Friday
            found nowhere x 3
            4 -1 200
            value value null Int 2 no square no square area 9
            1-3--6 1-3-5- -234-6 -2-4-6
            -1 3 20
            0 1 5
            -1 12 -2
            -1 12 -2
            set 3
            0 1
            say
            2
            0 -1 3
            other
            4
            other
            no name
            none

            """
        },
        // A literal condition never has the other value, so only the paths that it leaves count for smart casts.
        {
            "smart-casts-literals.silk",
            """
            3 -1
            3 -1
            3 -1
            3 -1
            6 -1
            Int 5, other, null
            5 -1 -3
            abc none
            Any?
            String

            """
        },
        // After 'x ?? return', 'x' is not null in the right operand of another '??' either. The loop in unreachable code only has to compile.
        {
            "smart-casts-coalescing.silk",
            """
            4 -1
            5 -1
            6 -2
            7 0
            0

            """
        },
        // After a test whose other outcome leaves, the variable has the proved type in the rest of the block.
        {
            "smart-casts-after-exit.silk",
            """
            AB <none>
            null, Int 5, other x, Shape 9, Tile 2 true
            at 0: a
            at 1: b
            at 2: c
            empty
            131 6
            -1 -4 -3
            side 2
            area 4, no square, area 9, no shape
            4
            area 16, no tile, three, area 25, nothing
            4 4
            13 -1 -2
            5 0
            text of 3
            fallback z
            a z

            """
        },
        // An exception may come before a test, with null and without, and what a 'finally' proves holds after it.
        {
            "smart-casts-exceptions.silk",
            """
            4
            0 4
            0
            0 -1
            caught 4
            4
            0 4
            0
            0 -2
            1 5
            1 no number
            1 4
            1 -3
            2 4
            2 no name
            2 boom
            2 no name
            3 text after 1
            3 no name after 1
            again
            3 text after 2
            again
            3 no name after 2
            4 4
            4 nothing assigned
            4 -4
            4 -4
            again
            no next
            2
            gave up
            parameter input
            inner
            no inner: other

            """
        },
        // After 'x!!', 'x as T' and 'x ?? return', and after a loop, what they prove holds.
        {
            "smart-casts-assertions.silk",
            """
            3
            3
            4 12 true true 3
            2
            2
            77 -1
            z45abcABCx7 q12aaq2
            2 8
            3 -1 1 2 4000
            0 3
            1 3
            2 3
            3 3
            29 ABC
            0 1
            1 1
            2 1
            3 1
            tile 4 3
            0 1
            1 1
            2 1
            3 1
            no text
            Aa6-?
            HI 2 8
            5
            2 8
            2
            3
            3 3
            3
            2 4
            3 4
            2

            """
        },
        // A value has the members of every type that is proved for it, and of the declared one, and converts to them.
        {
            "smart-casts-several-types.silk",
            """
            3 4
            3 4 1
            true true true
            10 1 11 q S2 tl Ntee 9 loud
            10 tee 16 true true true
            same
            shape shape tl
            1 9 S1
            13
            4 9
            4 4 tile
            13
            null null null
            1 9
            true false
            true false true 6
            false true
            false true false 6
            true true 2
            true false 2
            1 tee
            3 5 dog

            """
        },
        // A copy of a value that is not smart-cast is.
        {
            "smart-cast-copies.silk",
            """
            6
            A
            3
            1
            true
            NOTE
            5
            b
            none
            42
            99
            2 0
            14 null

            """
        },
        // A stored 'let' property is smart-cast like a variable, and so is 'self'.
        {
            "smart-casts-properties.silk",
            """
            Ann 3 true, nobody, 81, 1
            LIMA 16 15 7.5
            3 9 16 9 RED 3 r
            Tile(Side=3, Note=red)
            3
            ROME 8 7 3.5
            2 4 9 4 tile 2 -
            Tile(Side=2, Note=null)
            no home
            none, alone, 39 Monday true, ANN, 49 Monday true
            7 15 Rex true, 42 -41 true, 4 text! t, 4 9 Tile(Side=4, Note=null), other null
            boss of 3 Eve 3 true 3, shape Joe 3 true, person
            - BLUE 4 tile 5
            9 6
            pet Tim 1
            first! 1
            6 1
            50 Tile(Side=5, Note=null) 0 3 2

            """
        },
        // The operators for null on a value that is never null are only warnings.
        {
            "never-null-operators.silk",
            """
            3 true ANN A Ann 3 false true
            5 5 4 true 5 3
            7 6 1 1.5 Friday
            Rob null Joe false 4
            8
            Tile(Side=7) Tile(Side=21) 49 false Tile(Side=7) 2
            6 own
            Max 3 true Max false true
            4 text text false e
            41 41 42 true

            """
        },
        // A test for a type is false for null, and one for a nullable type is true. A cast says in its type whether it gives null.
        {
            "nullable-type-tests.silk",
            """
            false false false true true true
            true true true false false false
            true false true true false true
            false true false false true false
            false true true false true true
            true false false true false false
            null, Int 6, String 2, Point 3, Loud WOOF, other 2.5
            null null null null null null true true
            -1 0 null null true
            hey null null null null null false true
            3 0 h null true
            null 7 null null null null false true
            -1 7 null null true
            null null Rex WOOF null null false true
            -1 0 null null false
            null null Tom null null null false true
            -1 0 null null true
            null null null null Point(X=3, Y=4) null false true
            -1 0 null 7 true
            null null null null null Friday false true
            -1 0 null null true
            true false true false true false
            true false true true 5 5 5 5
            true true 1 2
            false true false false false true
            false true false true null null null null
            false false null null
            true true true 5 null null 6
            7
            11 16 6 5 6
            c false 2
            true true 2
            null 4 7 5 null String? null Int 5
            116 16
            4 WOOF true false
            5 Rex on off
            true false false false
            true true false false

            """
        },
        // The override is used wherever values are compared, and 'CompareTo' by a .NET list.
        {
            "overridden-equality.silk",
            """
            true false false false true false
            true true true false
            Ann nobody
            true false false true false
            true true true true false
            true false false
            true true
            true true false false
            0 1 2 -1
            0 1 2

            """
        },
        // The done-when program of V8.
        { "null-safety.silk", "0\nBOB\n<none>\n" },
        // A null reference is stored, passed and returned like a value.
        {
            "nullable-references.silk",
            """
            Box(Text=local, Item=assigned, Shape=null, Writer=null)
            Box(Text=null, Item=null, Shape=null, Writer=null)
            Box(Text=first, Item=null, Shape=null, Writer=null)
            Box(Text=a, Item=true, Shape=Tile, Writer=)
            Box(Text=argument, Item=null, Shape=Tile, Writer=null)
            Box(Text=null, Item=1.5, Shape=null, Writer=null)
            Box(Text=a, Item=null, Shape=null, Writer=null)
            Box(Text=null, Item=b, Shape=null, Writer=null)
            Box(Text=picked, Item=null, Shape=null, Writer=null)
            Box(Text=null, Item=5, Shape=Tile, Writer=null)
            Box(Text=null, Item=null, Shape=Square, Writer=null)
            Box(Text=later, Item=null, Shape=null, Writer=null)
            Box(Text=s, Item=c, Shape=Tile, Writer=null)
            Box(Text=null, Item=null, Shape=null, Writer=null)
            Box(Text=s, Item=null, Shape=null, Writer=null)
            Box(Text=null, Item=null, Shape=Tile, Writer=null)
            Box(Text=null, Item=null, Shape=Tile, Writer=null)
            Box(Text=local, Item=local, Shape=null, Writer=null)
            Box(Text=null, Item=1, Shape=null, Writer=null)
            true false true
            String? String? String? Any?
            Box(Text=null, Item=1.2, Shape=null, Writer=null)

            """
        },
        // The done-when program of V9.
        { "error-handling.silk", "5\n-1\nboom\ndone\n" },
        {
            "exceptions.silk",
            """
            first format
            second input
            third io
            7: too deep
            1
            outer
            2
            1
            306
            from a catch
            input

            """
        },
        {
            "rethrow.silk",
            """
            directly: true true
            after a test: true true
            finally of the nested 'try'
            in 'try': true true
            true
            caught in between: true true
            in 'catch': true true
            in 'catch' with a name: true true
            in 'finally': true true
            handled
            after another 'catch': true true
            attempt 3: true true
            through several calls: true true
            from another variable: true false
            finally of the nested 'try'
            as a value in 'try': true true
            as a value in 'catch': true true
            as a value in 'finally': true true
            as a value 0: true true
            as a value 1: true true
            as a value 2: true true
            as a value 3: true true
            as a value 4: true true
            as a value 5: true true
            106
            outer: true

            """
        },
        {
            "finally.silk",
            """
            try
            completed
            finally
            after
            try
            catch handled
            finally
            after
            try
            finally
            after
            any
            finally
            1
            finally
            caught
            finally 1
            finally 2
            finally 3
            finally of 1
            finally of 2
            inner of 1
            inner of 2
            inner of 3
            outer of 3
            inner of 4
            outer of 4
            inner 1 1
            outer 1
            0
            inner 1 1
            outer 1
            inner 2 1
            outer 2
            0
            inner 1 1
            outer 1
            5
            -- 0
            try
            catch rethrown
            finally
            TimeoutException: from the catch
            -- 1
            try
            finally
            FormatException: passes
            -- 2
            TimeoutException: from the finally
            -- 3
            TimeoutException: from the finally
            -- 4
            TimeoutException: always
            -- 5
            finally
            FormatException: not caught
            -- 6
            in the catch
            catch 1
            done 1
            caught catch 3
            done 3
            in the finally
            in the finally
            finally 1
            done 1
            caught finally 3
            done 3
            ArgumentException: last
            try
            finally
            after

            """
        },
        {
            "catch-types.silk",
            """
            qualified end, false, false
            alias file, false, false
            derived net 7, true, true
            base app, true, false
            any, false, false
            outer, true
            first
            same line
            next line
            3

            """
        },
        // 'throw' stands for a value of any type, and what is written before it has run.
        {
            "throw-as-value.silk",
            """
            Ann
            run 1: no name
            run 2: never
            two
            run 4: no name for 3
            1 -1
            run 6: no sign
            2
            run 8: odd
            run 9: negative
            4
            run 11: no cause
            run 12: cause
            note 1
            note 3
            add
            6
            note 1
            run 14: argument
            note 2
            run 15: named
            5
            run 17: receiver
            run 18: change
            42
            run 20: reference
            3
            run 22: condition
            1 2
            run 24: subject
            2
            run 26: only 5
            run 27: no owner
            run 28: no sides
            note 1
            finally 0
            in try
            total 1
            in catch
            caught
            in finally
            note 1
            add
            finally 1
            102
            total 2
            2
            caught
            10

            """
        },
        // A call of a function that returns 'Nothing' does too, and no code after it runs.
        {
            "nothing-functions.silk",
            """
            42
            given
            one
            12
            no logger
            0
            0 0
            1 1
            refused 2 2
            forwarded 3 3
            first 4
            other second 5
            counted to 3 6
            code 8 7
            note 2
            reason 2! 8
            note 2
            named 2? 9
            always 10
            error 11
            no value 12
            two 13
            no number 14
            note 1
            argument 15
            note 3
            reordered 16
            other s: logged 17
            other s: aborted 18
            other s: aborted 19
            note 7
            quit
            s quit 8 20
            other struct 21
            other gave 1 22
            other s: gave 2 23
            other check 1 24
            2
            other overflow 2 25
            1
            other overflow 5 26
            value -1

            """
        },
        // A 'try' gives the value of its 'try' block, or of the 'catch' block that ran.
        {
            "try-as-value.silk",
            """
            5
            -1
            42
            -1
            15
            Int64 1
            Int64 5000000000
            Byte 44
            Byte 7
            when
            Byte 2
            4
            null
            finally
            10
            finally
            -5
            8
            12
            10
            note 1
            fails 2
            note 4
            134
            note 1
            fails 2
            381
            fails 3
            9
            fails 0
            2
            fails 5
            44
            true
            Double
            untold
            12
            4
            -1
            fails 1
            caught
            1
            from the 'try'

            """
        },
        // What is before a 'try' is evaluated first and keeps its value.
        {
            "try-evaluation-order.silk",
            """
            fails: false
            [ABD] 124
            [ABD] 241
            [B] 729
            [ABD] 6
            [ABD] 1-2-4
            [AB] a12
            [ABD] true
            [B] 24
            [ABD] 124
            [ABD] 124
            [B] 2
            [B] 10 1 20
            [B] 21
            [B] 41
            [B] true
            [B] false
            [B] 51
            [B] true
            [B] false
            [B] 5 9
            [B] 6
            [B] 3 60
            [B] 4 60
            [B] 1
            [] 1
            [AB] 1x
            [B] x1
            [BBD] c4z
            fails: true
            [ABCD] 134
            [ABCD] 341
            [BC] 739
            [ABCD] 4
            [ABCD] 1-3-4
            [ABC] a13
            [ABCD] false
            [BC] 51
            [ABCD] 134
            [ABCD] 134
            [B] 1
            [B] 10 0 20
            [B] 20
            [B] 42
            [B] false
            [B] true
            [B] 52
            [B] false
            [B] true
            [B] 6 9
            [B] 8
            [B] 4 60
            [B] 6 60
            [B] 2
            [] 2
            [AB] caughtx
            [B] xcaught
            [BBD] yb4
            [AB] no element
            [A] no element

            """
        },
        // A 'try' works wherever a value does, and runs only when that part of the code is evaluated.
        {
            "try-positions.silk",
            """
            [A2A1A] 0
            [AAA] 3
            [A] zero
            [A2A] 1
            [A] 2
            [A] other
            [A] zero
            [A] different
            [A01] range
            [A] seven
            [A] equal
            [A0] range
            [A] true
            [] true
            [A] 0
            [A] 0
            [A] 1
            [A] 1
            [A] false
            [] true
            [A] -1
            [A] -1
            [A] 0
            [A] 0
            [] false
            [A] false
            [] 3
            [] 1
            [] 6
            [] 4
            [] 1
            [A] 426
            [] 4
            [A] 7
            [A] 11
            [AF] 13
            [AC] 11
            [AF] 13

            """
        },
        // A jump out of a 'try' in a loop goes where it goes without one, after the 'finally' blocks.
        {
            "exceptions-in-loops.silk",
            """
            f251 c252 f252 t253 f253 a253 c254 f254 a254 t255 f255 a255
            f1 c2 f2 a2 t3 f3 a3 t4 f4 a4 t5 f5 a5 end
            c1 f1 t2 f2 t3 f3
            1 3 c6
            11 f f F 21 f c f end2 F row2 f C F f F
            10000

            """
        },
        // Each kind of member throws to its caller for -1 and handles an exception for 0. For 1, nothing throws.
        {
            "exceptions-in-members.silk",
            """
            caught class method
            class method handles
            5
            1
            caught struct method
            struct method handles
            7
            7
            caught mutating method
            mutating method handles
            108
            9
            caught getter
            getter handles
            -1
            100
            caught setter
            setter handles
            set
            setter 100
            set
            caught init block
            init block handles
            0
            init block 100
            1
            caught constructor
            constructor handles
            0
            100
            caught initializer
            initializer handles
            -1
            100
            caught default method
            default method handles
            -1
            100

            """
        },
        // An exception that nothing handles ends the construction at the step where it is thrown, also in a header.
        {
            "exceptions-in-construction.silk",
            """
            -- 0
            first 1
            parse 4
            finally
            sum 5
            base 1 4
            half 2
            level 1
            kept 1
            level 4
            4
            -- 1
            first 1
            parse x
            finally
            sum 0
            base 1 -1
            TimeoutException: half
            -- 2
            first 1
            parse 1
            finally
            sum 2
            ArgumentException: same
            -- 3
            first 1
            parse 5
            sum 6
            base 1 5
            super done own 5
            5
            -- 4
            first 1
            parse n
            sum 3
            base 1 2
            super done own 2
            self done
            2
            -- 5
            first 1
            TimeoutException: header
            -- 6
            height 3
            parse x
            Size(Width=9, Height=3)
            -- 7
            FormatException: before X
            -- 8
            FormatException: before Y
            -- 9
            FormatException: after Y
            -- 10
            11

            """
        },
        // A default value that throws or has a 'try' runs only when its argument is left out.
        {
            "exceptions-in-defaults.silk",
            """
            3
            7
            1
            finally of 5
            5 2 4
            finally of 0
            0 -1 3
            0 1 2
            5
            20
            a unread
            b unread
            ArgumentException: no x
            finally of 0
            TimeoutException: no c
            ArgumentException: no low
            FormatException: no message
            TimeoutException: given

            """
        },
        // What a struct keeps when an exception ends its change: all of it in a variable, nothing in a property.
        {
            "exceptions-and-structs.silk",
            """
            caught
            locals 0: 1, 0 0 7
            caught
            locals 1: 1102, 0 0 7
            caught
            locals 2: 1, 0 0 7
            locals 3: 106, 0 0 7
            caught
            locals 4: 0, 0 0 7
            caught
            locals 5: 0, 0 0 7
            caught
            locals 6: 0, 1 1 7
            locals 7: 0, 3 1 7
            caught
            locals 8: 0, 0 0 7
            caught
            locals 9: 0, 0 10 7
            locals 10: 0, 0 10 10
            caught
            properties 0: 0, 0 0 7
            properties 1: 2, 0 0 7
            caught
            properties 2: 0, 0 0 7
            caught
            properties 3: 0, 0 0 7
            caught
            properties 4: 0, 0 0 7
            caught
            properties 5: 0, 0 0 7
            get
            caught
            properties 6: 0, 0 0 7
            get
            caught
            properties 7: 0, 0 0 7
            caught
            properties 8: 0, 0 0 7
            get
            set 40
            get
            set 42
            properties 9: 0, 0 0 7

            """
        },
        // A jump on the right of a '??' leaves the function or loop for null, and 'Print' takes operands of any two types.
        {
            "leave-on-null.silk",
            """
            8 -1
            ABC
            note 1
            after
            7
            note 1
            -1
            1 -3
            guarded
            B none A
            9 -7 -8 6
            9 5 100
            5 0
            1 1 2
            2 1 1
            next 3
            last 2
            next 5
            1
            null
            read ab
            2 -5 4
            5
            unknown
            0.5
            a
            2.5
            1.5
            null
            0.5
            Tile(Side=1)

            """
        },
        // A '!!' runs its operand once and gives a value without the '?'.
        {
            "not-null.silk",
            """
            3 BOB 6 -5 false B 5
            5 Int? Int fg Bob5
            16 16 4 5 6 true
            yes
            five
            1
            2
            5 5 5 5
            5 4
            3
            6
            ab Tile(Side=5) 5
            2 3 7 235
            6 5 8

            """
        },
        // Each kind of function has default values that are null or test the parameters before them.
        {
            "null-defaults.silk",
            """
            null 0, abc 3, null 0, null 4
            null 0, abc 3, null 4
            true false, false true, true true
            none A 2 none t
            42 4, 1 null
            trace null
            trace 2
            null 2 2
            1 1 1
            trace null
            null null 7
            2 30
            5 97 true null null null
            null null null x Friday Place(X=1, Name=null, Text=1)
            Place(X=null, Name=null, Text=nowhere) Place(X=1, Name=null, Text=1) Place(X=null, Name=n, Text=n)
            null 0 0, Anna 4 8
            12 48, null 0
            null 4 null, Anna 4 null, null -1 null, Anna 4 Place(X=2, Name=null, Text=2)
            3 null
            8 8
            3 null
            [null -1 -1], [xy 2 2], [null -1 2], null 5, Place(X=3, Name=null, Text=3) 3
            title 5 null, null 0 null, q 1 Place(X=1, Name=null, Text=1), null title 5 null, 3 v4
            card null 0 null, card abc 3 null, null card null 0 null, null b

            """
        },
        // Each side of a '??' runs at most once, and what it gives has the type that both sides unify to.
        {
            "null-coalescing.silk",
            """
            text a
            a
            text null
            text b
            b
            number 1
            1
            number null
            other
            9
            number null
            number null
            other
            9
            number null
            number 2
            2
            number null
            number null
            4
            11
            2 0 3
            Point(X=1, Y=2) 4 5
            flag
            0 System.Int32, 5 System.Int64, 5 System.Int64, 6 System.Int64
            200 System.Byte, 1 System.Byte, 5 System.Double
            5 System.Int32, 1 System.Int32
            false true true
            System.Int64 1 System.Int64
            250 System.Byte 3 System.Double
            5 text 5 System.Int64 System.Double
            1 4 3 3
            Rex Rex
            Int Int? Int?
            Monday false
            false true true true
            3
            7 3 6
            5 7 8 11 52 13
            1 false 5 System.Int64 System.Byte
            System.Byte System.Byte
            4 yes null Rex
            2.5 System.Int64 3 null
            5
            5
            1
            null true 7 System.Int64 System.Byte
            null System.Byte
            null no Point(X=1, Y=2) Al
            null null null x
            null
            none
            null

            """
        },
        {
            "assignment-in-try.silk",
            """
            42
            -1
            43
            -1
            value 5
            format
            other
            completed
            caught
            failed
            11
            11
            attempt 1
            attempt 2
            7
            parsed 8080
            8080 text
            80 default
            80 error
            level 1
            3
            no width

            """
        },
        {
            "safe-assignment.silk",
            """
            find
            value 3
            find
            3
            find
            value 4
            find
            7
            value 9
            get label
            set label
            get label
            4 13 1.6 200 base! note
            null c
            12 2
            8
            20 true
            me
            value 6
            6
            16 16 true
            value 0
            value 1
            value 2
            molk
            aXc
            4 9

            """
        },
        {
            "safe-call-chains.silk",
            """
            b
            null
            1
            7
            -1
            b
            b null true
            child of a
            next 1
            next 2
            add 1 2
            3
            child of a
            child of b
            null
            child of a
            child of b
            null
            child of a
            child of b
            add 10 5
            15
            next 3
            k
            null
            k
            *
            1
            1
            a: x
            add 1 2
            say chain
            b: chain
            point 7
            b: from a
            abc4d
            a: if
            a: when
            a: loop 0
            a: loop 1
            a: body
            b: inner body
            ..b
            a: lines
            b: if lines
            b: when lines

            """
        },
        {
            "nullable-text-and-equality.silk",
            """
            Al == Al: true true true
            Al == null: false false false
            null == null: true true true
            30 == 30: true true true
            0 == null: false false false
            null == null: true true true
            NaN == NaN: false true true
            0.5 == 0.5: true true true
            NaN == null: false false false
            null == null: true true true
            Place(City=Lima, Zip=null) == Place(City=Lima, Zip=null): true true true
            Place(City=Lima, Zip=null) == Place(City=Lima, Zip=1): false false false
            null == Place(City=null, Zip=null): false false false
            Rex == Rex: true true true
            Rex == null: false false false
            2.5 == 2.5: true true true
            2.5 == null: false false false
            null: true, 30: false
            Al
            30
            Place(City=Lima, Zip=null) Rex
            thing 2.5, open true
            null
            null
            null null
            thing null, open null
            null
            $null null
            4 null
            Person(Name=Ann, Nick=A, Age=30, Home=Place(City=Lima, Zip=15001))
            Person(Name=Ann, Nick=null, Age=null, Home=null)
            Person(Name=Ann, Nick=A, Age=30, Home=Place(City=Lima, Zip=15001))
            Person(Name=Ann, Nick=null, Age=30, Home=Place(City=Lima, Zip=15001))
            true
            true true false false

            """
        },
        // Null is no number, and a struct in a '?' is boxed as itself.
        {
            "nullable-values.silk",
            """
            Row(Flag=true, Letter=c, Small=200, Ratio=0.5, Day=Friday, Id=00000000-0000-0000-0000-000000000000, At=Point(X=1, Y=2))
            Row(Flag=null, Letter=null, Small=null, Ratio=null, Day=null, Id=null, At=null)
            Box(Number=1, Wide=2, Item=5)
            Box(Number=null, Wide=6, Item=null)
            echo
            echo
            Box(Number=null, Wide=null, Item=7)
            Box(Number=3, Wide=4, Item=null)
            Box(Number=null, Wide=null, Item=x)
            Box(Number=null, Wide=null, Item=null)
            Box(Number=null, Wide=8, Item=1)
            Box(Number=97, Wide=97, Item=5)
            Box(Number=null, Wide=-5, Item=0.5)
            Box(Number=null, Wide=null, Item=null)
            Box(Number=null, Wide=null, Item=Point(X=1, Y=null))
            Box(Number=9, Wide=9, Item=Monday)
            Box(Number=null, Wide=null, Item=null)
            Box(Number=null, Wide=4, Item=Point(X=3, Y=4))
            Box(Number=null, Wide=null, Item=null)
            echo
            Box(Number=null, Wide=10, Item=null)
            Box(Number=1, Wide=1, Item=1)
            Box(Number=null, Wide=null, Item=1)
            Box(Number=null, Wide=null, Item=null)
            Box(Number=null, Wide=3, Item=2)
            true false true

            """
        },
        // The receiver runs once, and what comes after '?.' only if there is one.
        {
            "safe-calls.silk",
            """
            Name: Shown(Value=Rex)
            Age: Shown(Value=3)
            Tag: Shown(Value=3)
            no Tag: Shown(Value=null)
            Owner: Shown(Value=Ann)
            no Owner: Shown(Value=null)
            Kind: Shown(Value=dog)
            Sound: Shown(Value=Woof)
            Mother: Shown(Value=null)
            SuperSound: Shown(Value=... Woof)
            class: Shown(Value=good)
            null: Shown(Value=null)
            null: Shown(Value=null)
            null: Shown(Value=null)
            null: Shown(Value=null)
            override: Shown(Value=Woof)
            same: Shown(Value=dog)
            find
            next 1
            Older: Shown(Value=4)
            find
            next 2
            Older: Shown(Value=5)
            find
            next 3
            next 4
            Older: Shown(Value=15)
            find
            null: Shown(Value=null)
            find
            null: Shown(Value=null)
            find
            null: Shown(Value=null)
            Pick: Shown(Value=Int 1)
            Pick: Shown(Value=Long 1)
            Pick: Shown(Value=String a)
            Wide: Shown(Value=1 end)
            Wide: Shown(Value=2 z)
            named: Shown(Value=Rex)
            named: Shown(Value=Rex greets you)
            boxed: Shown(Value=counter 4)
            null: Shown(Value=null)
            Count: Shown(Value=1)
            Step: Shown(Value=5)
            Name: Shown(Value=counter 1)
            next 5
            Plus: Shown(Value=Counter(Count=6, Step=5))
            Plus: Shown(Value=11)
            null: Shown(Value=null)
            null: Shown(Value=null)
            Item: Shown(Value=Counter(Count=8, Step=null))
            Item: Shown(Value=counter 8)
            null: Shown(Value=null)
            ToLong: Shown(Value=41)
            ToString: Shown(Value=41)
            CompareTo: Shown(Value=-1)
            GetHashCode: Shown(Value=41)
            Equals: Shown(Value=true)
            null: Shown(Value=null)
            null: Shown(Value=null)
            Length: Shown(Value=3)
            null: Shown(Value=null)
            Substring: Shown(Value=b)
            null: Shown(Value=null)
            widened: Shown(Value=3)
            Any: Shown(Value=abc)
            enum: Shown(Value=Monday)
            enum: Shown(Value=1)
            field: Shown(Value=3)
            Length: Shown(Value=5)
            Hours: Shown(Value=1)
            Add: Shown(Value=01:31:00)
            1 Shown(Value=3) Shown(Value=Int 1)
            2 Shown(Value=null) Shown(Value=null)
            calls 5

            """
        },
        { "numeric-conversions.silk", "1666666666.6666667\n2\n200\n33\n255\n46\n705032704 4294967295 0.1\n" },
        // The defaults are those of the first declaration.
        {
            "overridden-defaults.silk",
            """
            Tile 30 31, Tile 2 3, Tile 30 4
            Tile 30 7, Tile 30 7, Tile 30 7
            Tile 30 31, Square at 5
            red Square at 1, red Square at 1, Square at 1
            Square 20 21, Square at 5

            """
        },
        // Parameters are readable at runtime; Parameters_HaveNamesInMetadata checks their names.
        { "parameters.silk", "echo\nanswer\n42\ntrue\n" },
        // The done-when program of V6.
        { "person.silk", "0\nHi, I'm Alice\ntrue\n" },
        { "print-bool.silk", "true\nfalse\ntrue\n" },
        {
            "super-init.silk",
            """
            Main: argument
            Third: default
            Third: base argument
            Second: base argument
            First: default
            First: property
            First: block 8
            Second: property
            Second: block 1 8
            Third: property
            Third: block 8
            Third: body 8
            --
            Second: delegation
            Second: default
            Second: base argument
            First: default
            First: property
            First: block 15
            Second: property
            Second: block 3 15
            Second: body abc
            Third: property
            Third: block 15
            Third: body abc
            --
            Third: delegation
            Third: base argument
            Second: base argument
            First: default
            First: property
            First: block 4
            Second: property
            Second: block 1 4
            Third: property
            Third: block 4
            Third: body 4
            Third: body true

            """
        },
        {
            "super.silk",
            """
            Rex makes a sound: woof
            energy becomes 1002
            Rex eats 2
            energy becomes 1005
            Rex eats 5
            3 300
            true
            true
            true
            true
            Dog, an Animal, a Dog

            """
        },
        {
            "protected-members.silk",
            """
            interest 5
            true -65 false -65
            moved out 5, moved in 5, done, false: -70 55
            seen 0, limit -100, audited 56
            audited 56, limit -100, true
            opened 0, limit 0, false

            """
        },
        {
            "property-overrides.silk",
            """
            no sides
            creating a shape
            four sides
            tag flat becomes flat!
            square: area 4, scale 4, 4 sides, tag flat!
            2
            no sides
            creating a shape
            a circle keeps its scale, not 12
            a circle keeps its scale, not 11
            circle: area 3, scale 10, 0 sides, tag none!
            no sides
            creating a shape
            a circle keeps its scale, not 12
            a circle keeps its scale, not 11
            dot: area 0, scale 10, 7 sides, tag tiny
            2
            count 2
            100

            """
        },
        {
            "property-write-back.silk",
            """
            home 6
            away 2
            Score(Home=Counter(Count=6), Away=Counter(Count=2))
            {X=0,Y=0,Width=120,Height=60}
            120
            true

            """
        },
        // An interpolation in a raw string may span lines.
        { "raw-string-interpolation.silk", "3\n" },
        { "returns.silk", "7\nhello\ntrue\n5\n9\n" },
        { "separators.silk", "3 6\n2\n12\nfalse\ntea 250\nend\n" },
        // The done-when program of V7: a call through an interface reaches an override below the class that implements it.
        { "shapes.silk", "square 4 true\n" },
        { "shared-names.silk", "true Monday\nfalse Friday\n4\nleaf of tree\n41\n42\ntrue\n4\n7\n" },
        // Each soft keyword names something outside its own context.
        { "soft-keywords.silk", "14\n8 8\n7\n3\n5\n1\n" },
        { "static-calls.silk", "7\n20\nvoid\nbody\n42\ntrue\n8\n" },
        // The done-when program of V5.
        { "point-and-counter.silk", "1\ntrue\n1\n" },
        {
            "struct-bodies.silk",
            """
            Money(Cents=1250) is 12 euros
            Money(Cents=2000) true Money(Cents=5)
            oven: Temperature(Celsius=200)
            200 is hot
            Trip(From=12, To=40, Source=text) is 28 long

            """
        },
        {
            "struct-conditionals.silk",
            """
            origin
            on an axis
            elsewhere
            Point(X=9, Y=9) Point(X=1, Y=2) Point(X=0, Y=0)
            Point(X=0, Y=0) to Point(X=3, Y=4)
            Point(X=1, Y=2) to Point(X=3, Y=4)
            -1 7
            true false
            Point(X=1, Y=2), 5 EUR

            """
        },
        { "struct-constructors.silk", "3\n3\n9\n2\n4\n30\n9\n3\ntrue\n" },
        {
            "struct-equality.silk",
            "true true false\ntrue\nfalse\ntrue\ntrue false\ntrue false false\na point, an object equal to it\n"
        },
        {
            "struct-interfaces.silk",
            """
            Tile, blue, side 3, area 9
            Hello, blue
            side 3, area 9, true
            Welcome, Ann!
            Counter(Count=5) Counter(Count=17) true
            Counter(Count=18) Counter(Count=17)
            Counter(Count=5)

            """
        },
        {
            "struct-generated-members.silk",
            """
            Point(X=1, Y=2)
            Point(X=1, Y=5)
            Point(X=1, Y=2) is unchanged, and true
            Line(Name=a b, Start=Point(X=1, Y=2), End=Point(X=3, Y=2), Dashed=true, Width=1.5)
            Line(Name=a b, Start=Point(X=1, Y=2), End=Point(X=1, Y=2), Dashed=false, Width=1.5)
            12 EUR
            Item(Name=pen, Price=12 EUR)
            3 x 12 EUR, 1250
            Empty() true

            """
        },
        { "struct-methods.silk", "3\n30\n4\n5\n6\n17\nfits 3\ntoo long\n" },
        { "struct-mutation.silk", "Ann: 300\ntrue false 247\n147 247\n247 497\nAnn: 497, Bob: 5, Bob: 10\n" },
        { "structs.silk", "1\nwidth 3, height 4\n6\n3\n" },
        // An initializer that calls a function reads a later property as zero.
        {
            "top-level-properties.silk",
            """
            opening with a price of 0
            selling 2 of 8
            selling 1 of 8
            30 EUR after 2 changes
            4 sold, 3 changes
            Shelf(Left=13, Right=100)
            front till, opened after 3 changes, price 10
            5 EUR
            50 EUR

            """
        },
        { "variables.silk", "Silk\n" },
        // Overloads, conditionals and comparisons of classes and interfaces that are related.
        {
            "related-types.silk",
            """
            a dog, an animal, an animal, something
            costs 12, is called rect, costs 12
            Ada Ada 3 one
            Tom rect 8 the letter a
            Rex Litter Pack
            found Ada, another dog, no dog, 1.5
            true true false
            true true true false false

            """
        },
        // The operand of each test and cast is evaluated once, and the first matching `when` entry runs.
        {
            "type-tests.silk",
            """
            true true true false true
            40 12 1
            next pen
            true
            next World
            World, 90 pages
            true true false false
            7 true
            true blue
            true 2
            4
            10 4 8
            false true Friday
            atlas
            item
            seven number text price something else
            next World
            matched once

            """
        },
        {
            "visibility.silk",
            """
            true false 8
            Ann Lee has 2, openedopened1
            11
            33
            hello from Ann!
            Ann served 3, 33
            bb1
            visible hidden

            """
        },
    };

    /// <summary>
    /// Fixtures that fail to compile, with every diagnostic each reports, in order, as
    /// <c>id line:column: message</c>.
    /// </summary>
    public static TheoryData<string, string[]> FailingFixtures { get; } = new()
    {
        // Nothing cascades from abandoned statements: the names they reached are declared,
        // typed Error, and each ends its path with an unknown outcome.
        {
            "errors/abandoned-statements.silk",
            [
                $"{Parser.UnexpectedToken.Id} 1:13: Unexpected ')'",
                $"{Parser.UnexpectedToken.Id} 5:1: Unexpected '}}'",
                $"{Parser.UnexpectedToken.Id} 9:9: Unexpected ')'",
                $"{Parser.UnexpectedToken.Id} 11:13: Unexpected ')'",
                $"{Parser.UnexpectedToken.Id} 14:17: Unexpected ')'",
                $"{Parser.UnexpectedToken.Id} 20:13: Unexpected ')'",
            ]
        },
        // A backslash does not continue a string onto the next line, so both errors stay on that line.
        {
            "errors/backslash-at-line-end.silk",
            [
                $"{Lexer.UnterminatedString.Id} 2:14: Unterminated string literal",
                $"{Lexer.InvalidEscapeSequence.Id} 2:15: Invalid escape sequence '\\'",
            ]
        },
        // A block open in the interpolation of a string cut off at its line break ends there
        // too: nothing about its missing '}', and nothing on the lines after.
        { "errors/block-cut-off-in-interpolation.silk", [$"{Lexer.UnterminatedString.Id} 2:20: Unterminated string literal"] },
        // A value whose type can never be called is reported as such, not as unsupported.
        { "errors/call-value.silk", [$"{Binder.NotCallableValue.Id} 2:5: A value of type 'Int' cannot be called"] },
        {
            "errors/base-constructor.silk",
            [
                $"{Binder.BaseConstructorNotCalled.Id} 9:21: Base class 'Base' must be called with parentheses: 'Base(...)'",
                $"{Binder.BaseConstructorNotCalled.Id} 10:51: Base class 'Base' must be called with parentheses: 'Base(...)'",
                $"{Binder.BaseCallMissing.Id} 11:33: The constructor must have ': super(...)' because 'Base' has no accessible constructor without arguments",
                $"{Binder.InaccessibleMember.Id} 12:21: 'Hidden' is private and cannot be used here",
                $"{Binder.ArgumentTypeMismatch.Id} 13:33: Argument for parameter 'text' of 'HasPrivate': cannot convert type 'Int' to 'String'",
                $"{Binder.ArgumentTypeMismatch.Id} 14:24: Argument for parameter 'Size' of 'Base': cannot convert type 'String' to 'Int'",
                $"{Binder.MissingArgument.Id} 15:25: No argument for parameter 'Size' of 'Base'",
                $"{Binder.UnknownArgumentName.Id} 16:29: 'Base' has no parameter named 'Nope'",
                $"{Binder.TooManyArguments.Id} 17:30: Too many arguments for 'Base': it takes 2",
                $"{Binder.NoMatchingOverload.Id} 18:20: No overload of 'Exception' accepts these arguments",
                $"{Binder.SelfInBaseArguments.Id} 19:35: 'self' cannot be used in the arguments of the base constructor, which run before the object exists",
                $"{Binder.SelfInBaseArguments.Id} 20:24: 'super' cannot be used in the arguments of the base constructor, which run before the object exists",
                $"{Binder.SelfInBaseArguments.Id} 21:22: 'Own' cannot be used in the arguments of the base constructor, which run before the object exists",
                $"{Binder.SelfInBaseArguments.Id} 22:28: 'Own' cannot be used in the arguments of the base constructor, which run before the object exists",
                $"{Binder.SelfInBaseArguments.Id} 23:28: 'Size' cannot be used in the arguments of the base constructor, which run before the object exists",
                $"{Binder.SelfInBaseArguments.Id} 24:34: 'Value' cannot be used in the arguments of the base constructor, which run before the object exists",
                $"{Binder.ReturnNotAllowed.Id} 25:32: 'return' is not allowed in the arguments of a base constructor",
            ]
        },
        {
            "errors/class-base-types.silk",
            [
                $"{Binder.FinalClassExtended.Id} 7:22: Class 'Final' is final and cannot be extended; declare it 'open' to allow subclasses",
                $"{Binder.CannotExtendType.Id} 8:23: Cannot extend 'String' because it is a sealed .NET class",
                $"{Binder.CannotExtendType.Id} 9:24: Cannot extend 'Console' because it is a static .NET class",
                $"{Binder.CannotExtendType.Id} 10:26: Cannot extend 'ValueType' because .NET does not allow subclasses of it",
                $"{Binder.CannotExtendType.Id} 11:21: Cannot extend 'Enum' because .NET does not allow subclasses of it",
                $"{Binder.CannotExtendType.Id} 12:22: Cannot extend 'Array' because .NET does not allow subclasses of it",
                $"{Binder.CannotExtendType.Id} 13:25: Cannot extend 'Delegate' because .NET does not allow subclasses of it",
                $"{Binder.CannotExtendType.Id} 14:23: Cannot extend 'Action' because .NET does not allow subclasses of it",
                $"{Binder.CannotExtendType.Id} 15:20: Cannot extend 'Any' because every class already extends it",
                $"{Binder.CannotExtendType.Id} 16:20: Cannot extend 'Int' because it is a struct",
                $"{Binder.CannotExtendType.Id} 17:20: Cannot extend 'DayOfWeek' because .NET does not allow subclasses of it",
                $"{Binder.CannotExtendType.Id} 18:23: Cannot extend 'Size' because it is a struct",
                $"{Binder.SeveralBaseClasses.Id} 19:28: Class 'ExtendsTwo' can have only one base class; it already extends 'Open'",
                $"{Binder.UndefinedType.Id} 20:24: The type 'Missing' could not be found",
                $"{Binder.MembersNotImplemented.Id} 21:7: 'ImplementsInterface' does not implement 'IDisposable.Dispose()'",
                $"{Binder.UnsupportedConstruct.Id} 22:24: A generic type is not yet supported by the compiler",
                $"{Binder.MembersNotImplemented.Id} 23:7: 'ExtendsAbstract' does not implement 'Stream.CanRead: Bool', 'Stream.CanSeek: Bool', 'Stream.CanWrite: Bool', 'Stream.Length: Long', 'Stream.Position: Long', 'Stream.Flush()', 'Stream.Read(Array<UInt8>, Int, Int): Int', 'Stream.Seek(Long, SeekOrigin): Long', 'Stream.SetLength(Long)' and 'Stream.Write(Array<UInt8>, Int, Int)'",
                $"{Binder.CannotExtendType.Id} 24:30: Cannot extend '(Exception)' because the type is in parentheses",
                $"{Binder.CannotExtendType.Id} 25:35: Cannot extend 'Internal' because it is less visible than 'ExtendsLessVisible'",
                $"{Binder.BaseTypeCycle.Id} 27:11: The base types of 'A' lead back to 'A'",
                $"{Binder.BaseTypeCycle.Id} 28:11: The base types of 'B' lead back to 'B'",
                $"{Binder.BaseTypeCycle.Id} 29:11: The base types of 'C' lead back to 'C'",
                $"{Binder.BaseTypeCycle.Id} 30:16: The base types of 'D' lead back to 'D'",
                $"{Binder.BaseTypeCycle.Id} 31:16: The base types of 'E' lead back to 'E'",
                $"{Binder.BaseTypeCycle.Id} 32:15: The base types of 'Outer' lead back to 'Outer'",
                $"{Binder.ModifiersCannotBeCombined.Id} 36:6: 'open' and 'final' cannot be combined",
                $"{Binder.ModifiersCannotBeCombined.Id} 37:10: 'abstract' and 'open' cannot be combined",
                $"{Binder.CannotCreateType.Id} 41:5: Cannot create 'Abstract' because it is an abstract class",
            ]
        },
        {
            "errors/class-inheritance.silk",
            [
                $"{Binder.CannotAssignToLet.Id} 10:9: Cannot assign to 'Name' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotAssignToLet.Id} 11:14: Cannot assign to 'Name' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.UsedBeforeObjectAssigned.Id} 12:9: 'Speak' cannot be used until property 'Own' is assigned",
                $"{Binder.UsedBeforeObjectAssigned.Id} 13:14: 'Rename' cannot be used until property 'Own' is assigned",
                $"{Binder.InaccessibleMember.Id} 17:15: 'Secret' is private and cannot be used here",
                $"{Binder.InaccessibleMember.Id} 18:20: 'Secret' is private and cannot be used here",
                $"{Binder.ProtectedMemberOfOtherReceiver.Id} 20:21: 'Animal.Shared' is protected; in 'Dog' it needs a receiver of type 'Dog'",
                $"{Binder.UndefinedFunction.Id} 21:9: The function 'Missing' does not exist",
                $"{Binder.UnknownMember.Id} 22:14: The type 'Dog' has no member named 'Missing'",
                $"{Binder.UndefinedIdentifier.Id} 23:15: The name 'Unknown' does not exist in the current context",
                $"{Binder.CannotAssignToLet.Id} 24:9: Cannot assign to 'Name' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.ArgumentTypeMismatch.Id} 25:15: Argument for parameter 'times' of 'Animal.Speak': cannot convert type 'String' to 'Int'",
                $"{Binder.MissingArgument.Id} 26:20: No argument for parameter 'times' of 'Animal.Speak'",
                $"{Binder.TypeMismatch.Id} 35:34: Cannot convert type 'Animal' to 'Dog'",
                $"{Binder.TypeMismatch.Id} 37:20: Cannot convert type 'Animal' to 'Dog'",
                $"{Binder.TypeMismatch.Id} 38:20: Cannot convert type 'Cat' to 'Dog'",
                $"{Binder.ArgumentTypeMismatch.Id} 39:10: Argument for parameter 'dog' of 'Take': cannot convert type 'Animal' to 'Dog'",
                $"{Binder.UndefinedBinaryOperator.Id} 41:14: Operator '===' cannot be applied to operands of type 'Dog' and 'Cat'",
                $"{Binder.UndefinedBinaryOperator.Id} 42:14: Operator '==' cannot be applied to operands of type 'Dog' and 'Cat'",
                $"{Binder.InaccessibleMember.Id} 43:9: 'Secret' is private and cannot be used here",
                $"{Binder.InaccessibleMember.Id} 44:9: 'Shared' is protected and cannot be used here",
                $"{Binder.UnknownMember.Id} 45:9: The type 'Dog' has no member named 'Bark'",
                $"{Binder.MemberIsNotStatic.Id} 46:9: 'Dog.Name' is not static; use it through a value of type 'Dog'",
                $"{Binder.ExpressionHasNoValue.Id} 47:15: An expression of type 'Unit' does not produce a value",
                $"{Binder.ParameterAlreadyGiven.Id} 48:25: Parameter 'times' of 'Animal.Speak' is given more than one argument",
                $"{Binder.TypeMismatch.Id} 49:18: Cannot convert type 'Dog' to 'Int'",
                $"{Binder.AmbiguousCall.Id} 50:15: The call to 'Handler.Same' is ambiguous between 2 overloads",
            ]
        },
        {
            "errors/explicit-members.silk",
            [
                $"{Binder.ExplicitMemberMissingOverride.Id} 5:29: 'A.F' must be marked 'override' because it implements an interface member",
                $"{Binder.ExplicitMemberMissingOverride.Id} 5:80: 'A.P' must be marked 'override' because it implements an interface member",
                $"{Binder.InterfaceNotListed.Id} 6:36: 'Unlisted' does not list 'B', so it cannot implement 'B.F'",
                $"{Binder.ExplicitInterfaceExpected.Id} 7:52: Only an interface can stand before the name of a member, and 'Base' is not one",
                $"{Binder.ExplicitMemberImplementsNothing.Id} 8:46: 'A' has no member that 'A.Nope' could implement",
                $"{Binder.ExplicitMemberImplementsNothing.Id} 8:74: 'A' has no member that 'A.F' could implement; 'A' declares 'F()'",
                $"{Binder.ModifierOfExplicitMember.Id} 9:31: 'A.F' cannot be 'open', because it can be used only through 'A'",
                $"{Binder.ModifierOfExplicitMember.Id} 9:61: 'A.G' cannot be 'private', because it can be used only through 'A'",
                $"{Binder.ModifierOfExplicitMember.Id} 9:105: 'A.P' cannot be 'abstract', because it can be used only through 'A'",
                $"{Binder.ImplementedExplicitlyTwice.Id} 13:21: 'C' already implements 'A.F' explicitly",
                $"{Binder.MissingBody.Id} 14:21: 'A.G' must have a body",
                $"{Binder.ExplicitPropertyWithSetter.Id} 15:20: 'A.P' cannot have a setter, because the interface property has none",
                $"{Binder.ExplicitPropertyInConstructor.Id} 18:36: 'B.F' cannot be declared in a primary constructor; declare it in the body of 'InConstructor'",
                $"{Binder.ExplicitPropertyWithoutValue.Id} 19:48: 'A.P' must have an initializer or an accessor with a body, because no other code can give it a value",
                $"{Binder.OverridesExplicitImplementation.Id} 20:33: 'F' overrides nothing; 'D' implements 'B.F' explicitly",
                $"{Binder.ExplicitMemberUsedOnType.Id} 21:42: 'D' implements 'B.F' only for 'B'; use it on '(self as B)'",
            ]
        },
        {
            "errors/hidden-members.silk",
            [
                $"{Binder.ConstructorPropertyHidesInherited.Id} 9:18: Property 'W' would hide 'Rect.W'; write 'W: Double' without 'let' for a plain constructor parameter",
                $"{Binder.HidesInheritedMember.Id} 11:10: 'Area' would hide the inherited method 'Rect.Area'",
                $"{Binder.HidesInheritedMember.Id} 15:9: 'Color' would hide the inherited property 'Rect.Color'",
                $"{Binder.HidesInheritedMember.Id} 16:9: 'Corner' would hide the inherited type 'Rect.Corner'",
                $"{Binder.DuplicateSymbol.Id} 17:9: A symbol named 'Edge' is already defined in this scope",
                $"{Binder.HidesInheritedMember.Id} 18:11: 'H' would hide the inherited property 'Rect.H'",
                $"{Binder.ConstructorPropertyHidesInherited.Id} 20:17: Property 'Color' would hide 'Rect.Color'; write 'Color: String' without 'let' for a plain constructor parameter",
                $"{Binder.ConstructorPropertyHidesInherited.Id} 22:19: Property 'HResult' would hide 'Exception.HResult'; write 'HResult: Int' without 'var' for a plain constructor parameter",
                $"{Binder.HidesInheritedMember.Id} 23:10: 'Source' would hide the inherited property 'Exception.Source'",
                $"{Binder.HidesInheritedMember.Id} 26:9: 'Null' would hide the inherited field 'TextWriter.Null'",
                $"{Binder.HidesInheritedMember.Id} 27:10: 'Dispose' would hide the inherited method 'TextWriter.Dispose'",
                $"{Binder.HidesInheritedMember.Id} 28:11: 'Write' would hide the inherited method 'StringWriter.Write'",
                $"{Binder.MissingOverride.Id} 35:22: 'Name' must be marked 'override' because it overrides 'Shape.Name'",
                $"{Binder.ConstructorPropertyHidesInherited.Id} 39:18: Property 'Tag' would hide 'Round.Tag'; write 'Tag: String' without 'let' for a plain constructor parameter",
                $"{Binder.MissingOverride.Id} 40:9: 'Sides' must be marked 'override' because it overrides 'Round.Sides'",
            ]
        },
        {
            "errors/method-overrides.silk",
            [
                $"{Binder.AbstractMemberWithPart.Id} 10:5: Abstract member 'Outline' cannot have a body",
                $"{Binder.MethodMissingBody.Id} 11:10: Method 'Forgotten' must have a body or be marked 'abstract'",
                $"{Binder.ModifiersCannotBeCombined.Id} 12:10: 'open' and 'final' cannot be combined",
                $"{Binder.ModifiersCannotBeCombined.Id} 13:10: 'open' and 'override' cannot be combined",
                $"{Binder.ModifiersCannotBeCombined.Id} 14:13: 'private' and 'open' cannot be combined",
                $"{Binder.ModifiersCannotBeCombined.Id} 15:13: 'private' and 'abstract' cannot be combined",
                $"{Binder.MembersNotImplemented.Id} 17:7: 'Square' does not implement 'Shape.Area(): Double' and 'Shape.Draw(Int)'",
                $"{Binder.OverrideNeedsType.Id} 19:19: 'Area' returns the inferred type 'Int', but 'Shape.Area' returns 'Double'; add the return type ': Double'",
                $"{Binder.MissingOverride.Id} 20:10: 'Draw' must be marked 'override' because it overrides 'Shape.Draw'",
                $"{Binder.OverridesNoSignature.Id} 21:19: 'Scale(String)' overrides nothing; 'Shape' declares 'Scale(Int)'",
                $"{Binder.OverrideReturnTypeMismatch.Id} 22:28: 'Count' returns 'Long', but 'Shape.Count' returns 'Int'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.CannotOverride.Id} 23:19: Cannot override 'Shape.Fixed' because it is not 'open'",
                $"{Binder.OverrideVisibilityMismatch.Id} 24:5: 'Inner' must be 'protected' like 'Shape.Inner'",
                $"{Binder.InaccessibleMember.Id} 25:19: 'Own' is private and cannot be used here",
                $"{Binder.HidesInheritedMember.Id} 26:19: 'Size' would hide the inherited property 'Shape.Size'",
                $"{Binder.OverridesNoMember.Id} 27:19: 'Missing' overrides nothing; no base type of 'Circle' has a member named 'Missing'",
                $"{Binder.CannotOverride.Id} 29:19: Cannot override 'Any.Finalize' because Silk does not support finalizers",
                $"{Binder.CannotOverride.Id} 30:19: Cannot override 'Any.MemberwiseClone' because it is not virtual in .NET",
                $"{Binder.CannotOverride.Id} 31:19: Cannot override 'Any.GetType' because it is not virtual in .NET",
                $"{Binder.OverrideReturnTypeMismatch.Id} 39:26: 'Any' returns 'Int', but 'Label.Any' returns 'Any'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.CannotOverride.Id} 42:19: Cannot override 'Sign.Text' because it is marked 'final'",
                $"{Binder.DefaultValueInOverride.Id} 45:36: Parameter 'size' cannot have a default value in an override; the overridden member declares the defaults",
                $"{Binder.OpenMemberOfFinalClass.Id} 47:16: 'Speak' is 'open', but class 'Closed' cannot be extended; declare the class 'open' or 'abstract'",
                $"{Binder.AbstractMemberOfConcreteClass.Id} 49:5: 'Listen' is 'abstract', but class 'Concrete' is not; declare the class 'abstract'",
                $"{Binder.MembersNotImplemented.Id} 54:7: 'Page' does not implement 'Printed.ToString(): String'",
                $"{Binder.OverrideReturnTypeMismatch.Id} 56:28: 'Flush' returns 'Int', but 'TextWriter.Flush' returns 'Unit'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.MissingOverride.Id} 68:10: 'Next' would hide 'Counter.Next'; give it another name",
            ]
        },
        {
            "errors/forgotten-abstract.silk",
            [
                $"{Binder.PropertyNotInitialized.Id} 7:9: Property 'Name' must be assigned by an initializer or an 'init' block, or be marked 'abstract'",
                $"{Binder.PropertyNotInitialized.Id} 8:9: Property 'Sides' must be assigned by an initializer or an 'init' block, or be marked 'abstract'",
                $"{Binder.PropertyNotInitialized.Id} 9:17: Property 'Id' must be assigned by an initializer or an 'init' block",
                $"{Binder.CannotOverride.Id} 15:18: Cannot override 'Shape.Color' because it is not 'open'",
                $"{Binder.AbstractMemberOfConcreteClass.Id} 20:5: 'Sound' is 'abstract', but class 'Animal' is not; declare the class 'abstract'",
                $"{Binder.AbstractMemberOfConcreteClass.Id} 29:5: 'Content' is 'abstract', but class 'Holder' is not; declare the class 'abstract'",
                $"{Binder.MembersNotImplemented.Id} 39:7: 'Round' does not implement 'Figure.Area(): Double'",
                $"{Binder.MembersNotImplemented.Id} 46:7: 'Tagged' does not implement 'Named.Name: String'",
                $"{Binder.MembersNotImplemented.Id} 52:13: 'Closed' does not implement 'Figure.Area(): Double'",
                $"{Binder.FinalClassExtended.Id} 53:16: Class 'Closed' is final and cannot be extended; declare it 'open' instead of 'final' to allow subclasses",
            ]
        },
        {
            "errors/protected-members.silk",
            [
                $"{Binder.ProtectedMemberOfOtherReceiver.Id} 14:15: 'Animal.Secret' is protected; in 'Dog' it needs a receiver of type 'Dog'",
                $"{Binder.ProtectedMemberOfOtherReceiver.Id} 15:15: 'Animal.Secret' is protected; in 'Dog' it needs a receiver of type 'Dog'",
                $"{Binder.ProtectedMemberOfOtherReceiver.Id} 16:15: 'Animal.Secret' is protected; in 'Dog' it needs a receiver of type 'Dog'",
                $"{Binder.ProtectedMemberOfOtherReceiver.Id} 17:15: 'Animal.Rest' is protected; in 'Dog' it needs a receiver of type 'Dog'",
                $"{Binder.CannotAssignToMember.Id} 18:15: Cannot assign to 'Animal.Age' because its setter is protected; in 'Dog' it needs a receiver of type 'Dog'",
                $"{Binder.ShowsLessVisibleType.Id} 22:18: 'Show' is 'public' but shows the type 'Chip', which is 'protected'",
                $"{Binder.ProtectedMemberOfOtherReceiver.Id} 26:50: 'Animal.Secret' is protected; in 'Puppy' it needs a receiver of type 'Puppy'",
                $"{Binder.ProtectedMemberOfOtherReceiver.Id} 26:62: 'Animal.Secret' is protected; in 'Puppy' it needs a receiver of type 'Puppy'",
                $"{Binder.ProtectedMemberOfOtherReceiver.Id} 29:55: 'Animal.Rest' is protected; in 'Puppy' it needs a receiver of type 'Puppy'",
                $"{Binder.InaccessibleMember.Id} 38:25: 'Base' is protected and cannot be used here",
                $"{Binder.InaccessibleMember.Id} 43:9: 'Secret' is protected and cannot be used here",
                $"{Binder.InaccessibleMember.Id} 44:9: 'Rest' is protected and cannot be used here",
                $"{Binder.CannotAssignToMember.Id} 45:9: Cannot assign to 'Animal.Age' because its setter is protected",
                $"{Binder.InaccessibleMember.Id} 46:9: 'Chip' is protected and cannot be used here",
            ]
        },
        {
            "errors/property-overrides.silk",
            [
                $"{Binder.AbstractMemberWithPart.Id} 13:5: Abstract member 'Wrong' cannot have an initializer",
                $"{Binder.AbstractMemberWithPart.Id} 14:5: Abstract member 'Computed' cannot have a body",
                $"{Binder.MissingPropertyType.Id} 15:18: Property 'Untyped' must have a type annotation because it has no initializer",
                $"{Binder.PrivateSetterOfOverridableProperty.Id} 17:9: 'abstract' property 'Hidden' cannot have a 'private' setter",
                $"{Binder.PrivateSetterOfOverridableProperty.Id} 19:9: 'open' property 'Own' cannot have a 'private' setter",
                $"{Binder.MethodMissingBody.Id} 20:10: Method 'Missing' must have a body or be marked 'abstract'",
                $"{Binder.MembersNotImplemented.Id} 23:7: 'Square' does not implement 'Shape.Area: Double', 'Shape.Scale: Int' and 'Shape.Draw()'",
                $"{Binder.OverrideReturnTypeMismatch.Id} 26:24: 'Area' returns 'Int', but 'Shape.Area' returns 'Double'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.MissingOverride.Id} 27:9: 'Sides' must be marked 'override' because it overrides 'Shape.Sides'",
                $"{Binder.OverrideWithoutSetter.Id} 28:18: Property 'Tag' must be declared with 'var' because 'Shape.Tag' has a setter",
                $"{Binder.OverridePropertyTypeMismatch.Id} 29:25: Property 'Owner' must have type 'Animal' like 'Shape.Owner', because it has a setter",
                $"{Binder.CannotOverride.Id} 30:18: Cannot override 'Shape.Id' because it is not 'open'",
                $"{Binder.OverrideSetterVisibilityMismatch.Id} 32:9: The setter of 'Scale' must be 'protected' like that of 'Shape.Scale'",
                $"{Binder.OverridesNoMember.Id} 33:18: 'Radius' overrides nothing; no base type of 'Circle' has a member named 'Radius'",
                $"{Binder.MembersNotImplemented.Id} 37:7: 'Dot' does not implement 'Shape.Draw()'",
                $"{Binder.CannotOverride.Id} 38:18: Cannot override 'Circle.Name' because it is marked 'final'",
                $"{Binder.OpenMemberOfFinalClass.Id} 48:16: 'Inner' is 'open', but class 'Closed' cannot be extended; declare the class 'open' or 'abstract'",
                $"{Binder.OverrideReturnTypeMismatch.Id} 51:27: 'Message' returns 'Int', but 'Exception.Message' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.CannotAssignToLet.Id} 58:10: Cannot assign to 'Value' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotCreateType.Id} 59:11: Cannot create 'Shape' because it is an abstract class",
                $"{Binder.MissingOverride.Id} 66:9: 'Next' would hide 'Counter.Next'; give it another name",
            ]
        },
        // The property takes the lambda of its delegate, so only the feature is reported, once for each property.
        {
            "errors/delegated-property-lambda.silk",
            [
                $"{Binder.UnsupportedConstruct.Id} 1:22: A delegated property ('by') is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 2:15: A delegated property ('by') is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 8:22: A delegated property ('by') is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 14:16: A delegated property ('by') is not yet supported by the compiler",
            ]
        },
        // The delegations parse, so what is reported is only that they are not supported yet.
        {
            "errors/delegation-on-next-line.silk",
            [
                $"{Binder.UnsupportedConstruct.Id} 4:5: Delegation with 'by' is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 9:9: A delegated property ('by') is not yet supported by the compiler",
            ]
        },
        {
            "errors/dotnet-equality.silk",
            [
                $"{Binder.UndefinedBinaryOperator.Id} 3:18: Operator '==' cannot be applied to operands of type 'Guid' and 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 4:28: Operator '!=' cannot be applied to operands of type 'DayOfWeek' and 'ConsoleColor'",
                $"{Binder.UndefinedBinaryOperator.Id} 5:15: Operator '===' cannot be applied to operands of type 'String' and 'String'",
                $"{Binder.UndefinedBinaryOperator.Id} 7:15: Operator '===' cannot be applied to operands of type 'Any' and 'Any'",
                $"{Binder.UndefinedBinaryOperator.Id} 8:28: Operator '!==' cannot be applied to operands of type 'DayOfWeek' and 'DayOfWeek'",
                $"{Binder.UndefinedBinaryOperator.Id} 9:25: Operator '===' cannot be applied to operands of type 'Version' and 'Random'",
                $"{Binder.UnsupportedConstruct.Id} 12:17: Comparing arrays with '==' is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 13:29: Comparing arrays with '==' is not yet supported by the compiler",
                $"{Binder.WhenExpressionMissingElse.Id} 14:15: 'when' must have an 'else' branch when its value is used, unless its entries cover every value",
            ]
        },
        // Flow analysis follows the properties through the initializers and each constructor.
        {
            "errors/class-initialization.silk",
            [
                $"{Binder.PropertyNotInitialized.Id} 2:9: Property 'Age' must be assigned by an initializer or an 'init' block",
                $"{Binder.UsedBeforeObjectAssigned.Id} 5:9: 'Greet' cannot be used until property 'Age' is assigned",
                $"{Binder.PropertyUsedBeforeAssigned.Id} 7:15: Property 'Email' must be assigned before it is used",
                $"{Binder.ReturnNotAllowed.Id} 8:9: 'return' is not allowed in an 'init' block",
                $"{Binder.PropertyUsedBeforeAssigned.Id} 10:25: Property 'Suffix' must be assigned before it is used",
                $"{Binder.ConstructorLeavesPropertyUnassigned.Id} 17:5: This constructor must assign property 'Y' on every path",
                $"{Binder.ConstructorLeavesPropertyUnassigned.Id} 20:20: This constructor must assign property 'Y' on every path",
                $"{Binder.ConstructorReturnsValue.Id} 23:16: A constructor cannot return a value",
                $"{Binder.DuplicateOverload.Id} 25:5: Function 'Point(Int)' is already declared; overloads must differ in parameter types",
                $"{Binder.ModifierDoesNotApply.Id} 26:5: 'private' does not apply to an 'init' block",
                $"{Binder.ModifierDoesNotApply.Id} 27:5: 'open' does not apply to a constructor",
                $"{Binder.UnassignedVariable.Id} 29:13: Variable 'parsed' must be assigned before it is used",
                $"{Binder.LetAlreadyAssigned.Id} 31:9: Cannot assign to 'X' because it is declared with 'let' and may already have been assigned",
                $"{Binder.UnreachableCode.Id} 33:9: Unreachable code",
                $"{Binder.UsedBeforeObjectAssigned.Id} 38:22: 'self' cannot be used until property 'Self' is assigned",
                $"{Binder.ConstructorMustDelegate.Id} 39:5: A constructor of 'Kept' must call another one with ': self(...)' because 'Kept' has a primary constructor",
            ]
        },
        // The branches of a conditional are followed although it has no value.
        {
            "errors/conditional-without-value.silk",
            [
                $"{Binder.ExpressionHasNoValue.Id} 7:18: An expression of type 'Unit' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 9:18: An expression of type 'Unit' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 15:18: An expression of type 'Unit' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 17:14: An expression of type 'Unit' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 19:9: An expression of type 'Unit' does not produce a value",
                $"{Binder.UnassignedVariable.Id} 22:11: Variable 'z' must be assigned before it is used",
            ]
        },
        {
            "errors/constructor-delegation.silk",
            [
                $"{Binder.ConstructorMustDelegate.Id} 3:5: A constructor of 'Point' must call another one with ': self(...)' because 'Point' has a primary constructor",
                $"{Binder.ConstructorWithoutParametersMustDelegate.Id} 4:5: A constructor of 'Point' must call another one with ': self(...)' because 'Point' has a primary constructor; for code that always runs, write 'init {{ ... }}'",
                $"{Binder.ConstructorCalledOutsideHeader.Id} 7:14: A constructor is called in the header of another one: 'init(...) : self(...)'",
                $"{Binder.SelfInDelegation.Id} 10:16: 'X' cannot be used in the arguments of 'self(...)', which run before the object exists",
                $"{Binder.SelfInDelegation.Id} 10:19: 'Sum' cannot be used in the arguments of 'self(...)', which run before the object exists",
                $"{Binder.ConstructorParameterUsedInMember.Id} 11:13: 'scale' is only a constructor parameter; declare it with 'let' or 'var' to use it in members",
                $"{Binder.ReturnNotAllowed.Id} 14:34: 'return' is not allowed in the arguments of 'self(...)'",
                $"{Binder.CannotAssignToLet.Id} 16:15: Cannot assign to 'X' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.ConstructorCalledOutsideHeader.Id} 17:14: A constructor is called in the header of another one: 'init(...) : self(...)'",
                $"{Binder.ConstructorParameterUsedInMember.Id} 19:30: 'scale' is only a parameter of the primary constructor, which has no value here",
                $"{Binder.SelfInDelegation.Id} 19:44: 'self' cannot be used in the arguments of 'self(...)', which run before the object exists",
                $"{Binder.ConstructorCalledOutsideHeader.Id} 20:17: A constructor is called only in the header of another one",
                $"{Binder.ConstructorParameterUsedInMember.Id} 21:27: 'scale' is only a constructor parameter; declare it with 'let' or 'var' to use it in members",
                $"{Binder.ConstructorCalledOutsideHeader.Id} 24:18: A constructor is called only in the header of another one; create a new object with 'Point(...)'",
                $"{Binder.ConstructorParameterUsedInMember.Id} 25:20: 'scale' is only a constructor parameter; declare it with 'let' or 'var' to use it in members",
                $"{Binder.DelegationCycle.Id} 30:23: The constructors of 'Loop' delegate to each other in a cycle",
                $"{Binder.DelegationCycle.Id} 31:21: The constructors of 'Loop' delegate to each other in a cycle",
                $"{Binder.DelegationCycle.Id} 32:21: The constructors of 'Loop' delegate to each other in a cycle",
                $"{Binder.LetAlreadyAssigned.Id} 36:9: Cannot assign to 'Kind' because it is declared with 'let' and may already have been assigned; declare it with 'var' to allow changes",
                $"{Binder.ConstructorCalledOutsideHeader.Id} 43:14: A constructor is called in the header of another one: 'init(...) : self(...)'",
                $"{Binder.UndefinedIdentifier.Id} 47:20: The name 'this' does not exist in the current context",
                $"{Binder.UndefinedFunction.Id} 48:14: The function 'this' does not exist",
                $"{Binder.UndefinedIdentifier.Id} 49:25: The name 'this' does not exist in the current context",
                $"{Binder.ConstructorCalledOutsideHeader.Id} 53:14: A constructor is called only in the header of another one; create a new object with 'Point(...)'",
            ]
        },
        // A broken member leaves the others bound, and its uses report nothing.
        {
            "errors/class-invalid-members.silk",
            [
                $"{Parser.ExpectedTokenAfter.Id} 2:25: Expected ':' after parameter name",
                $"{Binder.MethodMissingBody.Id} 3:10: Method 'Withdraw' must have a body",
                $"{Parser.ExpectedMemberDeclaration.Id} 4:5: Expected member declaration",
                $"{Binder.TypeMismatch.Id} 5:26: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedTokenAfter.Id} 6:28: Expected ':' after parameter name",
                $"{Parser.ExpectedToken.Id} 11:5: Expected '{{', got 'func'",
                $"{Binder.TypeMismatch.Id} 11:25: Cannot convert type 'String' to 'Int'",
            ]
        },
        {
            "errors/class-modifiers.silk",
            [
                $"{Binder.ModifierDoesNotApply.Id} 2:1: 'const' does not apply to a class",
                $"{Binder.ModifierDoesNotApply.Id} 3:1: 'operator' does not apply to a class",
                $"{Binder.ModifiersCannotBeCombined.Id} 4:54: 'private' and 'public' cannot be combined",
                $"{Binder.ModifierDoesNotApply.Id} 4:74: 'internal' does not apply to a constructor parameter without 'let' or 'var'",
                $"{Binder.ModifierDoesNotApply.Id} 6:9: 'final' does not apply to a getter",
                $"{Binder.ModifierDoesNotApply.Id} 7:9: 'open' does not apply to a setter",
                $"{Binder.RepeatedModifier.Id} 9:17: The modifier 'private' is repeated",
                $"{Binder.ModifiersCannotBeCombined.Id} 11:19: 'protected' and 'public' cannot be combined",
                $"{Binder.ModifiersCannotBeCombined.Id} 12:13: 'private' and 'internal' cannot be combined",
                $"{Binder.ModifierDoesNotApply.Id} 13:5: 'infix' does not apply to a property",
                $"{Binder.ModifierDoesNotApply.Id} 14:5: 'sealed' does not apply to a constructor",
                $"{Binder.RepeatedModifier.Id} 16:12: The modifier 'public' is repeated",
                $"{Binder.ModifierDoesNotApply.Id} 17:5: 'const' does not apply to a method",
                $"{Binder.ModifierDoesNotApply.Id} 19:1: 'override' does not apply to a function",
                $"{Binder.ModifierDoesNotApply.Id} 20:1: 'final' does not apply to a property",
                $"{Binder.ModifierDoesNotApply.Id} 23:5: 'const' does not apply to a local variable",
            ]
        },
        // Two members of a class with one name are reported at the second, and so are the names that no member can have.
        {
            "errors/class-taken-names.silk",
            [
                $"{Binder.TypeNamedProgram.Id} 1:7: A type cannot be named 'Program', which is the .NET class that holds top-level functions and properties",
                $"{Binder.DuplicateSymbol.Id} 3:9: A symbol named 'Owner' is already defined in this scope",
                $"{Binder.DuplicateSymbol.Id} 5:9: A symbol named 'Limit' is already defined in this scope",
                $"{Binder.DuplicateSymbol.Id} 6:10: A symbol named 'Balance' is already defined in this scope",
                $"{Binder.DuplicateSymbol.Id} 8:9: A symbol named 'Close' is already defined in this scope",
                $"{Binder.DuplicateOverload.Id} 10:10: Function 'Account.Add(Int)' is already declared; overloads must differ in parameter types",
                $"{Binder.MethodClashesWithAccessor.Id} 12:10: Method 'get_Limit' has the same signature as an accessor of property 'Limit'",
                $"{Binder.MethodClashesWithAccessor.Id} 13:10: Method 'set_Limit' has the same signature as an accessor of property 'Limit'",
                $"{Binder.MemberNamedLikeItsType.Id} 14:10: A member cannot have the name of its type, 'Account'",
                $"{Binder.PropertyNamedLikeCommonMember.Id} 15:9: A property cannot be named 'ToString', because every class has a member with that name",
                $"{Binder.DuplicateSymbol.Id} 16:11: A symbol named 'Limit' is already defined in this scope",
                $"{Binder.MemberNamedLikeItsType.Id} 18:17: A member cannot have the name of its type, 'Entry'",
                $"{Binder.PropertyNamedLikeCommonMember.Id} 18:33: A property cannot be named 'GetHashCode', because every class has a member with that name",
                $"{Binder.DuplicateOverload.Id} 21:6: Function 'Transfer(Int)' is already declared; overloads must differ in parameter types",
                $"{Binder.DuplicateOverload.Id} 22:7: Function 'Transfer(Int)' is already declared; overloads must differ in parameter types",
            ]
        },
        {
            "errors/class-unknown-types.silk",
            [
                $"{Binder.UndefinedType.Id} 2:23: The type 'Product' could not be found",
                $"{Binder.UndefinedType.Id} 3:16: The type 'Product' could not be found",
                $"{Binder.UndefinedFunction.Id} 4:16: The function 'Produce' does not exist",
                $"{Binder.UndefinedType.Id} 6:15: The type 'Product' could not be found",
                $"{Binder.UndefinedType.Id} 11:16: The type 'Product' could not be found",
                $"{Binder.UndefinedType.Id} 13:22: The type 'Product' could not be found",
                $"{Binder.UndefinedType.Id} 13:32: The type 'Product' could not be found",
                $"{Binder.UndefinedType.Id} 19:13: The type 'Product' could not be found",
            ]
        },
        // The other members of a class with a form that comes later are still checked. Uses of the form report nothing,
        // except those of the members that an extension block would add.
        {
            "errors/class-unsupported-forms.silk",
            [
                $"{Binder.UnsupportedConstruct.Id} 1:36: A 'vararg' parameter is not yet supported by the compiler",
                $"{Binder.TypeMismatch.Id} 4:25: Cannot convert type 'String' to 'Int'",
                $"{Binder.UnsupportedConstruct.Id} 7:1: The modifier 'sealed' is not yet supported by the compiler",
                $"{Binder.UndefinedType.Id} 7:51: The type 'Drawable' could not be found",
                $"{Binder.UnsupportedConstruct.Id} 7:67: Delegation with 'by' is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 9:5: An 'operator' method is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 10:5: An 'infix' method is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 11:5: A subscript is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 13:13: A generic class is not yet supported by the compiler",
                $"{Binder.TypeMismatch.Id} 14:25: Cannot convert type 'String' to 'Int'",
                $"{Binder.UnsupportedConstruct.Id} 17:17: A generic method is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 18:31: A constraint on a method is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 20:5: A nested enum is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 21:5: A nested object is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 22:5: A nested extension block is not yet supported by the compiler",
                $"{Binder.TypeMismatch.Id} 23:25: Cannot convert type 'String' to 'Int'",
                $"{Binder.UnsupportedConstruct.Id} 25:1: An 'operator' function is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 26:1: An 'infix' function is not yet supported by the compiler",
                $"{Binder.ModifierDoesNotApply.Id} 27:1: 'sealed' does not apply to a function",
                $"{Binder.UnsupportedConstruct.Id} 28:16: The modifier 'const' is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 45:5: A class declared in a function is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 50:14: A generic function is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 51:27: A constraint on a function is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 53:5: A local function declaration is not yet supported by the compiler",
            ]
        },
        // What .NET allows a base type or an override to have, and Silk cannot declare or extend.
        {
            "errors/dotnet-base-types.silk",
            [
                $"{Binder.CannotImplement.Id} 1:16: 'Events' cannot implement 'INotifyPropertyChanged.PropertyChanged' because Silk cannot declare events yet",
                $"{Binder.CannotImplement.Id} 2:17: 'Indexed' cannot implement 'ITuple.subscript' because Silk cannot declare indexers yet",
                $"{Binder.CannotImplement.Id} 3:23: 'GenericMethod' cannot implement 'IQueryProvider.CreateQuery' because Silk cannot declare generic methods yet",
                $"{Binder.CannotImplement.Id} 4:22: 'OutParameter' cannot implement 'ISpanFormattable.TryFormat' because Silk cannot declare 'out' parameters yet",
                $"{Binder.OverridesNoSignature.Id} 5:63: 'Compare(Any, Any)' overrides nothing; 'IComparer' declares 'Compare(Any?, Any?)'",
                $"{Binder.CannotExtendType.Id} 6:23: Cannot extend 'Group' because it has no accessible constructor",
                $"{Binder.HidesInheritedMember.Id} 7:60: 'Disposed' would hide the inherited event 'Component.Disposed'",
                $"{Binder.OverridesNoSignature.Id} 9:19: 'Write(String, Any)' overrides nothing; 'TextWriter' declares 'Write(String, Any?)'",
                $"{Binder.OverridesNoSignature.Id} 10:19: 'Close(Bool)' overrides nothing; 'StringWriter' declares 'Close()'",
                $"{Binder.OverrideReturnTypeMismatch.Id} 11:31: 'ToString' returns 'Int', but 'StringWriter.ToString' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.CannotOverride.Id} 12:19: Cannot override 'MarshalByRefObject.GetLifetimeService' because it is not virtual in .NET",
            ]
        },
        {
            "errors/dotnet-conversions.silk",
            [
                $"{Binder.DuplicateOverload.Id} 3:6: Function 'Show(Any)' is already declared; overloads must differ in parameter types",
                $"{Binder.TypeMismatch.Id} 7:18: Cannot convert type 'Any' to 'Int'",
                $"{Binder.TypeMismatch.Id} 8:26: Cannot convert type 'Stream' to 'IComparable'",
                $"{Binder.TypeMismatch.Id} 9:37: Cannot convert type 'Stream' to 'MemoryStream'",
                $"{Binder.TypeMismatch.Id} 10:26: Cannot convert type 'Int' to 'DayOfWeek'",
                $"{Binder.IncompatibleBranchTypes.Id} 11:18: The branches of '? :' have incompatible types 'Int' and 'String'",
                $"{Binder.InaccessibleMember.Id} 13:7: 'MemberwiseClone' is protected and cannot be used here",
                $"{Binder.UnknownMember.Id} 14:7: The type 'Any' has no member named 'ToUpper'",
                $"{Binder.TypeMismatch.Id} 16:24: Cannot convert type 'Int' to 'NInt'",
                $"{Binder.UnsupportedConstruct.Id} 17:19: An operator on 'NInt' or 'NUInt' is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 18:19: An operator on 'NInt' or 'NUInt' is not yet supported by the compiler",
            ]
        },
        {
            "errors/dotnet-indexers.silk",
            [
                $"{Binder.CannotIndex.Id} 5:12: A value of type 'Int' cannot be indexed",
                $"{Binder.CannotAssignToMember.Id} 6:10: Cannot assign to 'String.subscript' because it has no setter",
                $"{Binder.ArgumentTypeMismatch.Id} 7:17: Argument for parameter 'index' of 'String.subscript': cannot convert type 'String' to 'Int'",
                $"{Binder.TypeMismatch.Id} 10:13: Cannot convert type 'String' to 'Char'",
                $"{Binder.TooManyArguments.Id} 11:11: Too many arguments for 'StringBuilder.subscript': it takes 1",
                $"{Binder.TypeMismatch.Id} 14:16: Cannot convert type 'Int' to 'String'",
                $"{Binder.TypeMismatch.Id} 15:21: Cannot convert type 'Array<String>' to 'Int'",
                $"{Binder.CannotAssignToMember.Id} 16:14: Cannot assign to 'String.Length' because it has no setter",
                $"{Binder.UnneededNullOperator.Id} 17:16: '?[' is not needed because a value of type 'Array<String>' is never null",
                $"{Binder.MemberOfNullable.Id} 21:21: Cannot use 'ToString' on a value of type 'Any?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.MemberOfNullable.Id} 22:31: Cannot use 'ToString' on a value of type 'Any?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
            ]
        },
        // Each statement has one error, which names the reason, at the name it is about.
        {
            "errors/dotnet-members.silk",
            [
                $"{Binder.FunctionUsedAsValue.Id} 4:16: 'StringBuilder.ToString' is a method and must be called",
                $"{Binder.NotCallable.Id} 5:14: 'Length' is a property of type 'Int' and cannot be called",
                $"{Binder.MemberIsNotStatic.Id} 6:37: 'System.Text.StringBuilder.Length' is not static; use it through a value of type 'System.Text.StringBuilder'",
                $"{Binder.MemberIsStatic.Id} 7:13: 'Int.MaxValue' is static; use it through the type 'Int'",
                $"{Binder.CannotAssignToMember.Id} 9:11: Cannot assign to 'String.Length' because it has no setter",
                $"{Binder.CannotAssignToMember.Id} 10:9: Cannot assign to 'Int.MaxValue' because it is a constant",
                $"{Binder.CannotAssignToMember.Id} 11:12: Cannot assign to 'String.Empty' because it is a read-only field",
                $"{Binder.ExplicitConversionRequired.Id} 14:19: Cannot implicitly convert type 'Int' to 'UInt8' because the conversion could lose data; use 'ToUInt8()' to convert it",
                $"{Binder.CannotChangeMember.Id} 18:7: Cannot change 'X' because 'v' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.InvalidAssignmentTarget.Id} 21:5: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented",
            ]
        },
        // Each use is one error, at the name of the member, and nothing about what follows from it.
        {
            "errors/dotnet-nullability.silk",
            [
                $"{Binder.TypeMismatch.Id} 2:23: Cannot convert type 'String?' to 'String'",
                $"{Binder.MemberOfNullable.Id} 6:16: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 7:54: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.TypeMismatch.Id} 10:22: Cannot convert type 'Exception?' to 'Any'",
                $"{Binder.MemberOfNullable.Id} 11:26: Cannot use 'Source' on a value of type 'Exception?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.UndefinedBinaryOperator.Id} 12:18: Operator '+=' cannot be applied to operands of type 'String?' and 'String'",
                $"{Binder.NullToNonNullable.Id} 15:36: 'null' cannot be converted to 'String'; only a nullable type can hold it",
                $"{Binder.ArgumentTypeMismatch.Id} 16:13: Argument for parameter 'version' of 'Version': cannot convert type 'String?' to 'String'",
                $"{Binder.NullToNonNullable.Id} 17:26: 'null' cannot be converted to 'String'; only a nullable type can hold it",
                $"{Binder.TypeMismatch.Id} 18:25: Cannot convert type 'String?' to 'String'",
            ]
        },
        {
            "errors/dotnet-objects.silk",
            [
                $"{Binder.UnknownMember.Id} 5:8: The type 'StringBuilder' has no member named 'length'",
                $"{Binder.UnknownMember.Id} 6:11: The type 'String' has no member named 'AsSpan'",
                $"{Binder.CannotCreateType.Id} 9:15: Cannot create 'Stream' because it is an abstract class",
                $"{Binder.CannotCreateType.Id} 10:5: Cannot create 'Int' because it has no public constructor",
                $"{Binder.MemberIsStatic.Id} 13:19: 'Guid.NewGuid' is static; use it through the type 'Guid'",
                $"{Binder.UndefinedTypeInNamespace.Id} 14:12: The namespace 'System' has no type named 'Nope'",
                $"{Binder.UndefinedType.Id} 15:18: The type 'Text.StringBuilder' could not be found",
                $"{Binder.ObsoleteAsError.Id} 18:16: 'GetHashCode' is obsolete: HashCode is a mutable struct and should not be compared with other HashCodes. Use ToHashCode to retrieve the computed hash code.",
            ]
        },
        {
            "errors/dotnet-overloads.silk",
            [
                $"{Binder.TypeMismatch.Id} 6:26: Cannot convert type 'Int' to 'Decimal'",
                $"{Binder.ArgumentTypeMismatch.Id} 7:20: Argument for parameter 'd' of 'Decimal.Negate': cannot convert type 'Int' to 'Decimal'",
                $"{Binder.NoMatchingOverload.Id} 10:10: No overload of 'Math.Max' accepts these arguments",
                $"{Binder.NoMatchingOverload.Id} 11:21: No overload of 'StringBuilder.Insert' accepts these arguments",
                $"{Binder.AmbiguousCall.Id} 14:10: The call to 'Math.Round' is ambiguous between 2 overloads",
                $"{Binder.UndefinedIdentifier.Id} 17:40: The name 'missing' does not exist in the current context",
            ]
        },
        {
            "errors/dotnet-references.silk",
            [
                $"{Binder.ArgumentNeedsReference.Id} 8:23: Parameter 'result' of 'Int.TryParse' is passed by reference; write '&' before the argument",
                $"{Binder.ArgumentIsNotAReference.Id} 9:11: Parameter 'value' of 'Print' is not passed by reference; remove '&'",
                $"{Binder.ArgumentIsNotAReference.Id} 10:11: Parameter 'n' of 'Twice' is not passed by reference; remove '&'",
                $"{Binder.ReferenceNeedsVariable.Id} 13:24: '&' needs a variable, and a property is not one",
                $"{Binder.ReferenceNeedsVariable.Id} 14:24: '&' needs a variable, and a literal is not one",
                $"{Binder.ReferenceTypeMismatch.Id} 18:24: Parameter 'result' of 'Int.TryParse' needs a variable of type 'Int', not 'Long'",
                $"{Binder.CannotAssignToLet.Id} 22:28: Cannot assign to 'fixed' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.LetAlreadyAssigned.Id} 23:24: Cannot assign to 'fixed' because it is declared with 'let' and may already have been assigned",
                $"{Binder.UnassignedVariable.Id} 27:28: Variable 'unassigned' must be assigned before it is used",
                $"{Binder.NoMatchingOverload.Id} 31:9: No overload of 'Uri.TryCreate' accepts these arguments",
            ]
        },
        {
            "errors/dotnet-structs.silk",
            [
                $"{Binder.CannotChangeMember.Id} 6:7: Cannot change 'X' because 'p' is a parameter; copy it into a 'var' first",
                $"{Binder.CannotChangeMember.Id} 11:7: Cannot change 'X' because 'p' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotChangeMember.Id} 12:7: Cannot change 'Y' because 'p' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotChangeMember.Id} 14:17: Cannot change 'X' because it belongs to a copy returned by a call",
                $"{Binder.CannotChangeMember.Id} 15:17: Cannot change 'X' because 'Empty' is a read-only field",
                $"{Binder.CannotChangeMember.Id} 18:39: Cannot change 'X' because 'a' is a parameter; copy it into a 'var' first",
            ]
        },
        { "errors/duplicate-local.silk", [$"{Binder.DuplicateSymbol.Id} 3:9: A symbol named 'x' is already defined in this scope"] },
        // A malformed name in backticks is one error: its declaration and uses still match,
        // and an undefined name is quoted without its backticks.
        {
            "errors/escaped-identifiers.silk",
            [
                $"{Lexer.UnterminatedEscapedIdentifier.Id} 2:9: Escaped identifier is missing its closing '`'",
                $"{Lexer.InvalidEscapedIdentifier.Id} 4:9: Escaped identifier must contain a name",
                $"{Lexer.InvalidEscapedIdentifier.Id} 5:11: Escaped identifier must contain a name",
                $"{Binder.DuplicateSymbol.Id} 7:9: A symbol named 'count' is already defined in this scope",
                $"{Binder.UndefinedIdentifier.Id} 8:11: The name 'object' does not exist in the current context",
            ]
        },
        {
            "errors/implicit-members.silk",
            [
                $"{Binder.MemberOfUnknownType.Id} 8:13: Nothing here says which type '.Monday' is a member of; write the type before the '.'",
                $"{Binder.MemberOfUnknownType.Id} 9:11: Nothing here says which type '.Monday' is a member of; write the type before the '.'",
                $"{Binder.MemberOfUnknownType.Id} 10:21: Nothing here says which type '.Monday' is a member of; write the type before the '.'",
                $"{Binder.MemberOfUnknownType.Id} 11:8: Nothing here says which type '.Parse' is a member of; write the type before the '.'",
                $"{Binder.UnknownMember.Id} 14:25: The type 'DayOfWeek' has no member named 'Mondy'",
                $"{Binder.MemberIsNotStatic.Id} 15:22: 'String.Length' is not static; use it through a value of type 'String'",
                $"{Binder.MemberOfOtherType.Id} 16:22: 'Double.Sign' has type 'Int', and only a member of type 'Double' can be used here without its type; write the type before the '.'",
                $"{Binder.NoMatchingOverload.Id} 17:5: No overload of 'Two' accepts these arguments",
                $"{Binder.UndefinedIdentifier.Id} 20:5: The name 'missing' does not exist in the current context",
                $"{Binder.UndefinedIdentifier.Id} 21:29: The name 'missing' does not exist in the current context",
                $"{Binder.UnknownMember.Id} 23:22: The type 'DayOfWeek' has no member named 'Someday'",
                $"{Parser.UnexpectedToken.Id} 28:18: Unexpected '.'",
            ]
        },
        {
            "errors/imports.silk",
            [
                $"{Binder.ImportNotFound.Id} 1:15: Cannot import 'System.Txt.Json': 'System.Txt' does not exist",
                $"{Binder.ImportOfMember.Id} 2:20: Cannot import 'System.Math.Max': it is a member of the type 'Math', and only types and namespaces can be imported",
                $"{Binder.NamespaceAlias.Id} 3:23: The namespace 'System.Text' cannot have an alias; 'as' is only for types",
                $"{Parser.MissingSeparator.Id} 4:23: Consecutive directives on a line must be separated by ';' or a newline",
                $"{Parser.ExpectedName.Id} 7:1: Expected alias name",
                $"{Binder.UndefinedIdentifier.Id} 10:5: The name 'Text' does not exist in the current context",
                $"{Parser.ImportAfterDeclaration.Id} 13:1: An import must come before every other declaration",
                $"{Parser.NamespaceNotFirst.Id} 14:1: 'namespace' must come before every import and declaration",
                $"{Parser.ImportAfterDeclaration.Id} 15:1: An import must come before every other declaration",
                $"{Binder.ImportedNameTaken.Id} 15:48: The name 'Path' is already imported for 'System.IO.Path'; use 'as' to give one of them another name",
                $"{Parser.SecondNamespace.Id} 16:1: A file can have only one 'namespace'",
            ]
        },
        // Each form of a base type, an interface or a type test that comes later is reported once. Other fixtures have the rest.
        {
            "errors/inheritance-unsupported-forms.silk",
            [
                $"{Binder.UnsupportedConstruct.Id} 1:1: The modifier 'sealed' is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 2:16: A generic interface is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 3:17: A subscript is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 4:24: A subscript is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 5:21: A generic type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 6:28: A generic type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 7:30: A generic interface is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 9:5: A subscript is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 10:5: A subscript is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 15:10: A function type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 16:11: A function type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 17:10: A function type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 18:10: A generic type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 19:10: A generic type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 20:12: A function type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 22:12: A generic type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 23:13: A function type is not yet supported by the compiler",
            ]
        },
        // Uses that fit the members of two interfaces, and members that cannot implement the one of an interface that they match.
        {
            "errors/interface-conflicts.silk",
            [
                $"{Binder.AccessorForMethod.Id} 9:18: The getter of 'Lines.Next' cannot implement the method 'Reader.get_Next'; implement it explicitly, as 'override func Reader.get_Next'",
                $"{Binder.AccessorForMethod.Id} 11:31: The method 'Method.get_Next' cannot implement the getter of 'Counter.Next'; implement the property explicitly, as 'override let Counter.Next'",
                $"{Binder.ImplementationNotPublic.Id} 15:26: 'Hidden.Run' cannot implement 'Runs.Run' because it is internal; implement it explicitly, as 'override func Runs.Run'",
                $"{Binder.AmbiguousInterfaceMember.Id} 18:29: 'Get' is ambiguous between 'Text.Get' and 'Number.Get'; convert the value to one of these interfaces first",
            ]
        },
        {
            "errors/interface-defaults.silk",
            [
                $"{Binder.PrivateInterfaceMemberWithoutBody.Id} 5:18: A 'private' interface member must have a body",
                $"{Binder.DefaultPropertyWithoutBody.Id} 6:9: Default property 'P' needs a body for every accessor",
                $"{Binder.SeveralDefaults.Id} 15:21: 'Inherits' inherits 'F' from both 'A' and 'B'; override it to choose one",
                $"{Binder.SeveralDefaults.Id} 15:21: 'Inherits' inherits 'G' from both 'A' and 'B'; override it to choose one",
                $"{Binder.SeveralDefaults.Id} 16:24: 'Extends' inherits 'F' from both 'B' and 'A'; override it to choose one",
                $"{Binder.SeveralDefaults.Id} 16:24: 'Extends' inherits 'G' from both 'B' and 'A'; override it to choose one",
                $"{Binder.AmbiguousSuperMember.Id} 18:39: 'super.F' could mean 'A.F' or 'B.F'; name one with 'super<A>' or 'super<B>'",
                $"{Binder.SeveralDefaultValues.Id} 19:19: 'G' takes default values from both 'A.G' and 'B.G'; only one of them may declare defaults",
                $"{Binder.InaccessibleMember.Id} 19:36: 'Hidden' is private and cannot be used here",
                $"{Binder.HidesInheritedMember.Id} 23:32: 'F' would hide the inherited method 'Abstract.F'",
                $"{Binder.OverrideReturnTypeMismatch.Id} 24:38: 'F' returns 'Int', but 'A.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.MissingOverride.Id} 25:31: 'F' must be marked 'override' because it overrides 'A.F'",
                $"{Binder.SuperTypeNotListed.Id} 26:49: 'Nested' does not list 'B' as a base type, so 'super<B>' is not available",
                $"{Binder.TypeMismatch.Id} 29:28: Cannot convert type 'Overrides' to 'Extends'",
                $"{Binder.InaccessibleMember.Id} 31:13: 'Hidden' is private and cannot be used here",
            ]
        },
        {
            "errors/interfaces.silk",
            [
                $"{Binder.ListsOnlyInterfaces.Id} 8:27: 'Size' can list only interfaces, and 'Base' is not an interface",
                $"{Binder.InterfaceListedTwice.Id} 9:25: Interface 'Shape' is listed more than once",
                $"{Binder.ListsOnlyInterfaces.Id} 10:19: 'Wrong' can list only interfaces, and 'Base' is not an interface",
                $"{Binder.BaseTypeCycle.Id} 11:18: The base types of 'Loop' lead back to 'Loop'",
                $"{Binder.BaseTypeCycle.Id} 12:18: The base types of 'Pool' lead back to 'Pool'",
                $"{Binder.CannotExtendType.Id} 14:26: Cannot extend 'Hidden' because it is less visible than 'Shown'",
                $"{Binder.InterfaceWithParentheses.Id} 15:22: Interface 'Named' has no constructor; remove the parentheses",
                $"{Binder.InterfaceCannotHave.Id} 17:16: An interface cannot have a primary constructor",
                $"{Binder.InterfaceCannotHave.Id} 18:5: An interface cannot have a constructor",
                $"{Binder.InterfaceCannotHave.Id} 19:5: An interface cannot have an 'init' block",
                $"{Binder.InterfaceCannotHave.Id} 20:22: An interface cannot have a property initializer",
                $"{Binder.InterfaceCannotHave.Id} 21:29: An interface cannot have a backing field",
                $"{Binder.InterfaceCannotHave.Id} 22:11: An interface cannot have a nested type",
                $"{Binder.ModifierDoesNotApply.Id} 23:5: 'open' does not apply to an interface member",
                $"{Binder.ProtectedOutsideClass.Id} 24:5: 'protected' applies only to members of a class",
                $"{Binder.MutatingOutsideStruct.Id} 25:5: 'mutating' applies only to struct members",
                $"{Binder.PrivateInterfaceMemberWithoutBody.Id} 26:18: A 'private' interface member must have a body",
                $"{Binder.ModifierDoesNotApply.Id} 28:1: 'final' does not apply to an interface",
                $"{Binder.MembersNotImplemented.Id} 30:7: 'Empty' does not implement 'Shape.Area(): Double', 'Shape.Name: String' and 'Shape.Scale: Int'",
                $"{Binder.MissingOverrideOfInterfaceMember.Id} 31:30: 'Name' must be marked 'override' because it implements 'Named.Name'",
                $"{Binder.OverrideVisibilityMismatch.Id} 33:5: 'Area' must be 'public' like 'Shape.Area'",
                $"{Binder.OverrideReturnTypeMismatch.Id} 34:24: 'Name' returns 'Int', but 'Shape.Name' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.OverrideWithoutSetter.Id} 35:18: Property 'Scale' must be declared with 'var' because 'Shape.Scale' has a setter",
                $"{Binder.OverridesNoSignature.Id} 38:19: 'Area(Double)' overrides nothing; 'Shape' declares 'Area()'",
                $"{Binder.OverrideSetterVisibilityMismatch.Id} 41:9: The setter of 'Scale' must be 'public' like that of 'Shape.Scale'; remove 'private'",
                $"{Binder.HidesInheritedMember.Id} 43:29: 'Name' would hide the inherited property 'Named.Name'",
                $"{Binder.NoCommonReturnType.Id} 48:29: 'TextAndNumber' cannot inherit both 'Text.Get' and 'Number.Get' because no return type fits both",
                $"{Binder.CannotImplement.Id} 49:32: 'NumberAndValue' cannot implement 'Value.Get' because its type and the type of 'Number.Get' differ by boxing, which is not yet supported",
                $"{Binder.CannotCreateType.Id} 54:24: Cannot create 'Shape' because it is an interface",
                $"{Binder.TypeMismatch.Id} 55:24: Cannot convert type 'Shape' to 'Named'",
                $"{Binder.TypeMismatch.Id} 56:30: Cannot convert type 'Named' to 'Unmarked'",
                $"{Binder.ArgumentTypeMismatch.Id} 57:10: Argument for parameter 'unmarked' of 'Take': cannot convert type 'Named' to 'Unmarked'",
                $"{Binder.UnknownMember.Id} 58:11: The type 'Shape' has no member named 'Radius'",
                $"{Binder.MissingOverrideOfInterfaceMember.Id} 61:33: 'Name' must be marked 'override' because it implements 'Named.Name'",
            ]
        },
        { "errors/int-overflow.silk", [$"{Binder.IntegerLiteralOutOfRange.Id} 2:19: Integer literal '128' is out of range for type 'Int8'"] },
        // A '${' left open ends with its string at the line break: nothing about the
        // missing '}', and nothing on the lines after. When a string inside it is cut off
        // there, only that one is reported.
        {
            "errors/interpolation-at-line-end.silk",
            [
                $"{Lexer.UnterminatedString.Id} 2:18: Unterminated string literal",
                $"{Lexer.UnterminatedString.Id} 3:17: Unterminated string literal",
                $"{Lexer.InvalidEscapeSequence.Id} 3:18: Invalid escape sequence '\\'",
            ]
        },
        // The escaped character is shown whole, also when it is two UTF-16 code units long.
        {
            "errors/invalid-escapes.silk",
            [
                $"{Lexer.InvalidEscapeSequence.Id} 2:12: Invalid escape sequence '\\q'",
                $"{Lexer.InvalidEscapeSequence.Id} 3:12: Invalid escape sequence '\\😀'",
                $"{Lexer.InvalidEscapeSequence.Id} 5:15: Invalid escape sequence '\\😀'",
                $"{Lexer.InvalidEscapeSequence.Id} 6:14: Invalid escape sequence '\\😀'",
            ]
        },
        // What the lexer reports is not reported again by the parser, which still finds the errors after it.
        {
            "errors/invalid-characters.silk",
            [
                $"{Lexer.InvalidCharacter.Id} 1:5: Invalid character '$'",
                $"{Lexer.InvalidCharacter.Id} 4:13: Invalid character '#'",
                $"{Lexer.InvalidCharacter.Id} 6:14: Invalid character '#'",
                $"{Lexer.InvalidNumericLiteral.Id} 7:13: Invalid numeric literal '0x'",
                $"{Lexer.InvalidCharacter.Id} 8:13: Invalid character '😀'",
                $"{Parser.UnexpectedToken.Id} 9:13: Unexpected ')'",
            ]
        },
        // A line starting with '?.' continues the expression, and one starting with '...' or an
        // assignment operator does not.
        {
            "errors/line-continuation.silk",
            [
                $"{Binder.TypeMismatch.Id} 3:24: Cannot convert type 'Int' to 'Bool'",
                $"{Parser.UnexpectedToken.Id} 7:5: Unexpected '.'",
                $"{Parser.UnexpectedToken.Id} 11:5: Unexpected '='",
                $"{Parser.UnexpectedToken.Id} 13:6: Unexpected '='",
            ]
        },
        // A keyword on the line after a '.' is no member name, so each unfinished line has one error and the next
        // line is whole. An identifier there is a member name.
        {
            "errors/line-that-ends-in-dot.silk",
            [
                $"{Parser.ExpectedIdentifierAfterDot.Id} 2:1: Expected identifier after '.'",
                $"{Parser.ExpectedName.Id} 4:5: Expected member name",
                $"{Parser.ExpectedName.Id} 6:5: Expected member name",
                $"{Binder.TypeMismatch.Id} 6:34: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedIdentifierAfterDot.Id} 8:5: Expected identifier after '.'",
                $"{Parser.ExpectedName.Id} 10:5: Expected member name",
                $"{Parser.ExpectedName.Id} 13:9: Expected member name",
                $"{Parser.ExpectedName.Id} 15:5: Expected member name",
                $"{Parser.ExpectedName.Id} 18:1: Expected member name",
                $"{Parser.ExpectedName.Id} 20:5: Expected member name",
                $"{Binder.TypeMismatch.Id} 20:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedName.Id} 22:5: Expected member name",
                $"{Parser.ExpectedIdentifierAfterDot.Id} 24:5: Expected identifier after '.'",
                $"{Parser.ExpectedIdentifierAfterDot.Id} 26:5: Expected identifier after '.'",
                $"{Parser.ExpectedKeyPathMember.Id} 34:5: Expected member name after '.' in key path",
                $"{Binder.TypeMismatch.Id} 34:18: Cannot convert type 'String' to 'Int'",
            ]
        },
        // The text after a jump is not code. After a 'return' without a value, it is the broken value.
        {
            "errors/jump-before-junk.silk",
            [
                $"{Parser.MissingSeparator.Id} 1:24: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 3:26: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Binder.MissingReturnValue.Id} 5:17: Function 'H' must return a value of type 'Int'",
                $"{Parser.MissingSeparator.Id} 8:24: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 9:27: Consecutive statements on a line must be separated by ';' or a newline",
            ]
        },
        // An assignment has no value, so it cannot be the value of a jump.
        {
            "errors/jump-with-assignment.silk",
            [
                $"{Parser.UnexpectedToken.Id} 3:14: Unexpected '='",
                $"{Parser.UnexpectedToken.Id} 8:14: Unexpected '+='",
                $"{Parser.UnexpectedToken.Id} 12:13: Unexpected '='",
                $"{Parser.UnexpectedToken.Id} 17:22: Unexpected '='",
            ]
        },
        {
            "errors/assignment-in-try.silk",
            [
                $"{Binder.UnassignedVariable.Id} 9:15: Variable 'first' must be assigned before it is used",
                $"{Binder.LetAlreadyAssigned.Id} 10:9: Cannot assign to 'first' because it is declared with 'let' and may already have been assigned",
                $"{Binder.UnassignedVariable.Id} 15:15: Variable 'second' must be assigned before it is used",
                $"{Binder.LetAlreadyAssigned.Id} 17:5: Cannot assign to 'first' because it is declared with 'let' and may already have been assigned",
                $"{Binder.LetAlreadyAssigned.Id} 25:36: Cannot assign to 'n' because it is declared with 'let' and may already have been assigned",
                $"{Binder.UnassignedVariable.Id} 34:12: Variable 'n' must be assigned before it is used",
                $"{Binder.ConstructorLeavesPropertyUnassigned.Id} 45:17: This constructor must assign property 'Source' on every path",
                $"{Binder.LetAlreadyAssigned.Id} 48:13: Cannot assign to 'Number' because it is declared with 'let' and may already have been assigned",
                $"{Binder.PropertyUsedBeforeAssigned.Id} 63:19: Property 'Level' must be assigned before it is used",
                $"{Binder.LetAlreadyAssigned.Id} 65:13: Cannot assign to 'Level' because it is declared with 'let' and may already have been assigned",
            ]
        },
        { "errors/local-type-mismatch.silk", [$"{Binder.TypeMismatch.Id} 2:18: Cannot convert type 'String' to 'Int'"] },
        { "errors/member-call.silk", [$"{Binder.UndefinedIdentifier.Id} 2:5: The name 'Nope' does not exist in the current context"] },
        // The abandoned 'let' leaves the '}' to its block: one error, no second one at the end of the file.
        { "errors/missing-initializer.silk", [$"{Parser.UnexpectedToken.Id} 3:1: Unexpected '}}'"] },
        // 'Main' may be in what the missing '}' takes in, so it is not reported as missing.
        { "errors/missing-close-brace.silk", [$"{Parser.ExpectedToken.Id} 6:1: Expected '}}', got end of file"] },
        // The members after a missing '}' are read as statements, but are no errors of their own.
        { "errors/missing-close-brace-before-init.silk", [$"{Parser.ExpectedToken.Id} 10:1: Expected '}}', got end of file"] },
        // The declarations after a missing '}' are known before it, and may be ones that the open type cannot have.
        {
            "errors/missing-close-brace-before-declarations.silk",
            [
                $"{Binder.UndefinedFunction.Id} 6:5: The function 'Nope' does not exist",
                $"{Parser.ExpectedToken.Id} 26:1: Expected '}}', got end of file",
            ]
        },
        { "errors/missing-close-brace-before-extension.silk", [$"{Parser.ExpectedToken.Id} 8:1: Expected '}}', got end of file"] },
        { "errors/missing-close-brace-before-object.silk", [$"{Parser.ExpectedToken.Id} 8:1: Expected '}}', got end of file"] },
        // The '}' of a member without its '{' belongs to the member, so the members after it are bound.
        {
            "errors/member-without-open-brace.silk",
            [
                $"{Parser.ExpectedMemberDeclaration.Id} 2:14: Expected member declaration",
                $"{Parser.ExpectedToken.Id} 5:22: Expected '{{', got 'Print'",
                $"{Binder.TypeMismatch.Id} 6:25: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 11:25: Expected member declaration",
                $"{Parser.ExpectedToken.Id} 13:15: Expected '{{', got 'return'",
                $"{Parser.ExpectedToken.Id} 19:9: Expected '{{', got 'Print'",
                $"{Binder.TypeMismatch.Id} 21:21: Cannot convert type 'String' to 'Int'",
            ]
        },
        // The braces of the statements in a member without a body are not its body, whatever its first error is.
        {
            "errors/member-without-body-braces.silk",
            [
                $"{Parser.ExpectedToken.Id} 3:9: Expected '(', got 'if'",
                $"{Binder.TypeMismatch.Id} 5:21: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedToken.Id} 8:17: Expected ')', got 'if'",
                $"{Parser.ExpectedType.Id} 15:12: Expected type, got '='",
                $"{Parser.ExpectedTokenAfter.Id} 20:14: Expected ':' after parameter name",
                $"{Parser.ExpectedTokenAfter.Id} 24:20: Expected ':' after parameter name",
                $"{Binder.TypeMismatch.Id} 27:21: Cannot convert type 'String' to 'Int'",
            ]
        },
        {
            "errors/shared-names.silk",
            [
                $"{Binder.UnknownMemberOfHidingValue.Id} 5:16: The type 'Int' has no member named 'Entry'; 'Config' is a value here, not a type",
                $"{Binder.UnknownMember.Id} 6:21: The type 'Int' has no member named 'Entry'",
                $"{Binder.UnknownMemberOfHidingValue.Id} 13:12: The type 'Int' has no member named 'Shared'; 'Random' is a value here, not a type",
                $"{Binder.MemberIsStatic.Id} 14:12: 'Int.MaxValue' is static; use it through the type 'Int'",
                $"{Binder.UnknownMember.Id} 15:12: The type 'Int' has no member named 'Missing'",
                $"{Binder.UnknownMemberOfHidingValue.Id} 19:12: The type 'String' has no member named 'Console'; 'System' is a value here, not a namespace",
                $"{Binder.UnknownMember.Id} 23:13: The type 'Version' has no member named 'Missing'",
                $"{Binder.ArgumentTypeMismatch.Id} 24:19: Argument for parameter 'input' of 'Version.Parse': cannot convert type 'Int' to 'String'",
            ]
        },
        // The '}' of a statement without its '{' belongs to the statement, so the rest of the member and those after it are bound.
        {
            "errors/statement-without-open-brace.silk",
            [
                $"{Parser.ExpectedToken.Id} 3:18: Expected '{{', got 'Print'",
                $"{Binder.TypeMismatch.Id} 6:21: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedToken.Id} 11:13: Expected '{{', got 'Print'",
                $"{Binder.TypeMismatch.Id} 13:22: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedToken.Id} 17:39: Expected '{{', got 'return'",
                $"{Parser.ExpectedToken.Id} 22:13: Expected '{{', got '1'",
                $"{Binder.TypeMismatch.Id} 27:21: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedToken.Id} 31:23: Expected '{{', got '3'",
                $"{Parser.ExpectedToken.Id} 36:13: Expected '{{', got 'if'",
                $"{Binder.UndefinedBinaryOperator.Id} 38:19: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Parser.ExpectedToken.Id} 42:14: Expected '{{', got 'Print'",
            ]
        },
        // A body without braces is still the body of its statement: a loop variable is known in it, and what
        // continues the statement after it has no error of its own.
        {
            "errors/statement-without-braces.silk",
            [
                $"{Parser.ExpectedToken.Id} 3:9: Expected '{{', got 'Print'",
                $"{Parser.ExpectedToken.Id} 4:20: Expected '{{', got 'Print'",
                $"{Parser.ExpectedToken.Id} 6:9: Expected '{{', got 'let'",
                $"{Binder.UndefinedBinaryOperator.Id} 8:15: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Parser.ExpectedToken.Id} 13:9: Expected '{{', got 'a'",
                $"{Parser.ExpectedToken.Id} 16:8: Expected '{{', got 'a'",
                $"{Parser.ExpectedToken.Id} 18:9: Expected '{{', got 'a'",
                $"{Binder.TypeMismatch.Id} 18:13: Cannot convert type 'String' to 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 19:15: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Parser.ExpectedToken.Id} 23:9: Expected '{{', got 'Print'",
                $"{Parser.ExpectedToken.Id} 25:9: Expected '{{', got 'Print'",
                $"{Parser.ExpectedToken.Id} 27:9: Expected '{{', got 'Print'",
                $"{Binder.UndefinedBinaryOperator.Id} 27:19: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 29:19: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Parser.ExpectedToken.Id} 32:9: Expected '{{', got 'Print'",
                $"{Binder.UndefinedBinaryOperator.Id} 32:19: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Parser.ExpectedToken.Id} 34:9: Expected '{{', got 'Print'",
                $"{Parser.ExpectedToken.Id} 41:9: Expected '{{', got 'a'",
                $"{Parser.ExpectedToken.Id} 43:9: Expected '{{', got string",
                $"{Binder.UndefinedBinaryOperator.Id} 43:13: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Parser.ExpectedToken.Id} 44:14: Expected '{{', got 'return'",
                $"{Parser.ExpectedToken.Id} 48:9: Expected '{{', got '1'",
                $"{Parser.ExpectedToken.Id} 52:36: Expected '{{', got 'a'",
                $"{Binder.TypeMismatch.Id} 53:21: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedToken.Id} 56:14: Expected '{{', got 'then'",
                $"{Parser.ExpectedToken.Id} 59:9: Expected '{{', got 'Print'",
                $"{Parser.ExpectedToken.Id} 60:19: Expected '{{', got ':'",
                $"{Parser.ExpectedToken.Id} 62:24: Expected '{{', got 'to'",
                $"{Parser.ExpectedToken.Id} 64:10: Expected '{{', got '='",
                $"{Binder.UndefinedBinaryOperator.Id} 65:19: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Parser.ExpectedToken.Id} 66:21: Expected '{{', got 'to'",
                $"{Binder.TypeMismatch.Id} 67:25: Cannot convert type 'Int' to 'String'",
                $"{Parser.ExpectedToken.Id} 71:15: Expected '{{', got ':'",
                $"{Parser.ExpectedToken.Id} 75:16: Expected '{{', got 'do'",
                $"{Parser.ExpectedToken.Id} 80:9: Expected '{{', got 'Print'",
                $"{Parser.UnexpectedToken.Id} 81:11: Unexpected 'let'",
                $"{Binder.UndefinedBinaryOperator.Id} 82:19: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Parser.ExpectedToken.Id} 84:9: Expected '{{', got 'Print'",
                $"{Parser.UnexpectedToken.Id} 85:9: Unexpected ')'",
                $"{Binder.UndefinedBinaryOperator.Id} 86:19: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
                $"{Parser.ExpectedToken.Id} 87:14: Expected '{{', got ')'",
                $"{Binder.UndefinedBinaryOperator.Id} 89:15: Operator '*' cannot be applied to operands of type 'String' and 'Int'",
            ]
        },
        { "errors/missing-main.silk", [$"{Binder.MissingMainFunction.Id} 1:1: Program does not contain a 'Main' function suitable for an entry point"] },
        { "errors/missing-return.silk", [$"{Binder.MissingReturnValue.Id} 1:6: Function 'F' must return a value of type 'Int'"] },
        // An interpolation in a regular string cannot span lines: the string ends at the
        // first line break, and the rest of the expression is read as code.
        {
            "errors/multi-line-interpolation.silk",
            [
                $"{Lexer.UnterminatedString.Id} 2:20: Unterminated string literal",
                $"{Parser.MissingSeparator.Id} 3:10: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.UnexpectedToken.Id} 3:12: Unexpected string",
                $"{Lexer.UnterminatedString.Id} 3:13: Unterminated string literal",
            ]
        },
        { "errors/mutating-function.silk", [$"{Binder.MutatingOutsideStruct.Id} 1:1: 'mutating' applies only to struct members"] },
        // Each modifier is reported once, and the calls to its function report nothing more.
        {
            "errors/parameter-modifiers.silk",
            [
                $"{Binder.UnsupportedConstruct.Id} 1:14: A 'ref' parameter is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 2:10: A 'vararg' parameter is not yet supported by the compiler",
            ]
        },
        // The members of a class around a nested one need an object, and uses of a name that two members have report nothing.
        {
            "errors/nested-types.silk",
            [
                $"{Binder.UndefinedType.Id} 1:39: The type 'Badge' could not be found",
                $"{Binder.MemberIsNotStatic.Id} 3:32: 'Person.Name' is not static",
                $"{Binder.DuplicateSymbol.Id} 7:10: A symbol named 'Greet' is already defined in this scope",
                $"{Binder.DuplicateSymbol.Id} 8:9: A symbol named 'Badge' is already defined in this scope",
                $"{Binder.MemberNamedLikeItsType.Id} 9:11: A member cannot have the name of its type, 'Person'",
                $"{Binder.TypeInStruct.Id} 11:15: A struct cannot contain the type 'Line'; only classes can have nested types",
                $"{Binder.MemberIsNotStatic.Id} 14:35: 'Person.Name' is not static",
                $"{Binder.MemberIsNotStatic.Id} 15:23: 'Person.Sleep' is not static",
                $"{Binder.ArgumentTypeMismatch.Id} 17:24: Argument for parameter 'Kind' of 'Pet': cannot convert type 'Int' to 'String'",
                $"{Binder.DuplicateOverload.Id} 20:7: Function 'Total(Int)' is already declared; overloads must differ in parameter types",
                $"{Binder.UndefinedType.Id} 23:14: The type 'Pet' could not be found",
                $"{Binder.UnknownMember.Id} 25:13: The type 'Address' has no member named 'City'",
                $"{Binder.NotCallable.Id} 26:13: 'Street' is a property of type 'String' and cannot be called",
                $"{Binder.FunctionUsedAsValue.Id} 27:23: 'Pet.Wake' is a method and must be called",
                $"{Binder.MemberIsNotStatic.Id} 28:16: 'Person.Pet.Kind' is not static; use it through a value of type 'Person.Pet'",
                $"{Binder.TypeUsedAsValue.Id} 29:5: 'Person.Pet' is a type and cannot be used as a value",
                $"{Binder.TypeUsedAsValue.Id} 30:16: 'Person' is a type and cannot be used as a value",
                $"{Binder.UndefinedType.Id} 31:14: The type 'Person.Dog' could not be found",
                $"{Binder.UnknownMember.Id} 31:34: The type 'Person' has no member named 'Dog'",
                $"{Binder.TypeMismatch.Id} 33:12: Cannot convert type 'String' to 'Int'",
            ]
        },
        {
            "errors/nullable-values.silk",
            [
                $"{Binder.DefaultValueTypeMismatch.Id} 6:23: Default value of parameter 'n' of 'Default': cannot convert type 'Int?' to 'Int'",
                $"{Binder.StructContainsItself.Id} 8:33: Struct 'Node' contains itself: Node -> Node; use a class for a recursive structure",
                $"{Binder.MainInvalidReturnType.Id} 10:14: The entry point 'Main' must return 'Unit' or 'Int', not 'Int?'",
                $"{Binder.TypeMismatch.Id} 11:23: Cannot convert type 'Int?' to 'Int'",
                $"{Binder.ArgumentTypeMismatch.Id} 12:10: Argument for parameter 'n' of 'Take': cannot convert type 'Int?' to 'Long'",
                $"{Binder.UndefinedBinaryOperator.Id} 13:13: Operator '+' cannot be applied to operands of type 'Int?' and 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 15:11: Operator '+=' cannot be applied to operands of type 'Int?' and 'Int?'",
                $"{Binder.UndefinedUnaryOperator.Id} 16:10: Operator '++' cannot be applied to an operand of type 'Int?'",
                $"{Binder.UndefinedUnaryOperator.Id} 17:5: Operator '-' cannot be applied to an operand of type 'Int?'",
                $"{Binder.UndefinedUnaryOperator.Id} 18:5: Operator '!' cannot be applied to an operand of type 'Bool?'",
                $"{Binder.ConditionMustBeBool.Id} 19:8: A condition must be of type 'Bool', not 'Bool?'",
                $"{Binder.RangeBoundsMustBeIntegers.Id} 20:18: The bounds of a range must be integers, not 'Int?'",
                $"{Binder.IntegerLiteralOutOfRange.Id} 23:25: Integer literal '300' is out of range for type 'UInt8?'",
                $"{Binder.ExplicitConversionRequired.Id} 24:24: Cannot implicitly convert type 'Long?' to 'Int?' because the conversion could lose data; use '?.ToInt()' to convert it",
                $"{Binder.TypeMismatch.Id} 25:21: Cannot convert type 'Long?' to 'Int'",
                $"{Binder.TypeMismatch.Id} 26:25: Cannot convert type 'Int?' to 'String?'",
                $"{Binder.UnknownMember.Id} 28:13: The type 'Int' has no member named 'HasValue'",
            ]
        },
        {
            "errors/null-defaults.silk",
            [
                $"{Binder.NullToNonNullable.Id} 2:28: 'null' cannot be converted to 'String'; only a nullable type can hold it",
                $"{Binder.MemberOfNullable.Id} 3:43: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.DefaultValueTypeMismatch.Id} 4:43: Default value of parameter 'n' of 'SafeCall': cannot convert type 'Int?' to 'Int'",
                $"{Binder.DefaultValueTypeMismatch.Id} 5:37: Default value of parameter 'n' of 'Value': cannot convert type 'Int?' to 'Int'",
                $"{Binder.DefaultRefersToLaterParameter.Id} 6:21: The default value of 'a' can refer only to parameters declared before it, not to 'b'",
                $"{Binder.DefaultRefersToLaterParameter.Id} 7:26: The default value of 'a' can refer only to parameters declared before it, not to 'a'",
                $"{Binder.MemberOfNullable.Id} 8:60: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.DefaultValueTypeMismatch.Id} 9:26: Default value of parameter 'a' of 'WrongType': cannot convert type 'String' to 'Int?'",
                $"{Binder.NullWithoutType.Id} 10:24: 'null' has no type; write a value here instead",
                $"{Binder.ReturnInDefaultValue.Id} 11:34: 'return' is not allowed in a default value",
                $"{Binder.MemberOfNullable.Id} 12:74: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 12:86: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.UndefinedIdentifier.Id} 13:27: The name 'missing' does not exist in the current context",
                $"{Binder.DefaultValueChangesCopy.Id} 38:13: The default value of 'n' may change a copy of 'Counter', because 'Counter.Step' is 'mutating'; pass an argument for it",
            ]
        },
        {
            "errors/discarded-null.silk",
            [
                $"{Binder.NullWithoutType.Id} 4:5: 'null' has no type; write a value here instead",
                $"{Binder.NullWithoutType.Id} 5:6: 'null' has no type; write a value here instead",
                $"{Binder.NullWithoutType.Id} 6:5: 'null' has no type; write a value here instead",
                $"{Binder.NullWithoutType.Id} 7:12: 'null' has no type; write a value here instead",
                $"{Binder.NullWithoutType.Id} 7:26: 'null' has no type; write a value here instead",
                $"{Binder.NullWithoutType.Id} 8:17: 'null' has no type; write a value here instead",
            ]
        },
        {
            "errors/null-coalescing.silk",
            [
                $"{Binder.NullWithoutType.Id} 8:11: 'null' has no type; write a value here instead",
                $"{Binder.NullWithoutType.Id} 9:11: 'null' has no type; write a value here instead",
                $"{Binder.TypeInferredFromNull.Id} 10:13: The type of 'a' cannot be inferred from 'null'; add a type annotation",
                $"{Binder.IncompatibleBranchTypes.Id} 13:15: The branches of '??' have incompatible types 'Int' and 'Bool'",
                $"{Binder.IncompatibleBranchTypes.Id} 14:23: The branches of '? :' have incompatible types 'Int?' and 'String'",
                $"{Binder.TypeMismatch.Id} 15:23: Cannot convert type 'Int?' to 'Int'",
                $"{Binder.ExpressionHasNoValue.Id} 16:13: An expression of type 'Unit' does not produce a value",
                $"{Binder.UndefinedBinaryOperator.Id} 19:15: Operator '+' cannot be applied to operands of type 'Int' and 'Int?'",
                $"{Binder.UndefinedIdentifier.Id} 20:13: The name 'missing' does not exist in the current context",
                $"{Binder.UnneededNullOperator.Id} 23:17: '??' is not needed because a value of type 'String' is never null",
                $"{Binder.UnneededNullOperator.Id} 24:21: '??' is not needed because a value of type 'Int' is never null",
            ]
        },
        {
            "errors/not-null.silk",
            [
                $"{Binder.ReturnTypeCannotBeInferred.Id} 4:31: The return type of 'Inferred' cannot be inferred because its body depends on it; add a return type annotation",
                $"{Binder.MissingReturnValue.Id} 6:18: Function 'NoValue' must return a value of type 'Int'",
                $"{Binder.MissingReturnValue.Id} 9:6: Function 'FallsThrough' must return a value of type 'Int'",
                $"{Binder.JumpOutsideLoop.Id} 13:18: 'break' can only be used inside a loop",
                $"{Binder.ExpressionHasNoValue.Id} 16:18: An expression of type 'Nothing' does not produce a value",
                $"{Binder.NullWithoutType.Id} 26:5: 'null' has no type; write a value here instead",
                $"{Binder.ExpressionHasNoValue.Id} 27:5: An expression of type 'Unit' does not produce a value",
                $"{Binder.UndefinedIdentifier.Id} 28:5: The name 'missing' does not exist in the current context",
                $"{Binder.TypeMismatch.Id} 31:21: Cannot convert type 'Int' to 'String'",
                $"{Binder.UnknownMember.Id} 32:9: The type 'String' has no member named 'Missing'",
                $"{Binder.InvalidAssignmentTarget.Id} 33:5: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented",
                $"{Binder.InvalidAssignmentTarget.Id} 34:5: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented",
                $"{Binder.IncompatibleBranchTypes.Id} 37:16: The branches of '??' have incompatible types 'Int' and 'Bool'",
                $"{Binder.IncompatibleBranchTypes.Id} 38:19: The branches of '??' have incompatible types 'Int' and 'Bool'",
                $"{Binder.CannotChangeNullable.Id} 41:5: Cannot change 'c' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back",
                $"{Binder.CannotChangeNullable.Id} 42:5: Cannot change 'c' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back",
                $"{Binder.CannotChangeNullable.Id} 43:5: Cannot change 'c' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back",
                $"{Binder.CannotChangeNullable.Id} 44:5: Cannot change 'box!!.Item' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back",
                $"{Binder.UnneededNullOperator.Id} 47:8: '!!' is not needed because a value of type 'String' is never null",
                $"{Binder.UnneededNullOperator.Id} 48:16: '!!' is not needed because a value of type 'Int' is never null",
            ]
        },
        {
            "errors/safe-calls.silk",
            [
                $"{Binder.UnknownMember.Id} 18:7: The type 'Int' has no member named 'HasValue'",
                $"{Binder.UnknownMember.Id} 19:7: The type 'Int' has no member named 'Value'",
                $"{Binder.UnknownMember.Id} 20:7: The type 'Int' has no member named 'GetValueOrDefault'",
                $"{Binder.MemberOfNullable.Id} 21:7: Cannot use 'ToString' on a value of type 'Int?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 22:7: Cannot use 'Equals' on a value of type 'Int?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 23:7: Cannot use 'GetHashCode' on a value of type 'Int?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.UnknownMember.Id} 24:17: The type 'Int' has no member named 'HasValue'",
                $"{Binder.UnknownMember.Id} 25:17: The type 'Int' has no member named 'GetValueOrDefault'",
                $"{Binder.MemberIsStatic.Id} 26:17: 'Int.MaxValue' is static; use it through the type 'Int'",
                $"{Binder.InaccessibleMember.Id} 27:17: 'Hidden' is private and cannot be used here",
                $"{Binder.FunctionUsedAsValue.Id} 28:17: 'Logger.Add' is a method and must be called",
                $"{Binder.ArgumentTypeMismatch.Id} 29:21: Argument for parameter 'n' of 'Logger.Add': cannot convert type 'String' to 'Int'",
                $"{Binder.TypeMismatch.Id} 30:19: Cannot convert type 'Int?' to 'Int'",
                $"{Binder.MemberOfNullable.Id} 31:23: Cannot use 'Level' on a value of type 'Logger?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.UndefinedIdentifier.Id} 32:14: The name 'missing' does not exist in the current context",
                $"{Binder.NullWithoutType.Id} 33:15: 'null' has no type; write a value here instead",
                $"{Binder.SafeCallNeedsValue.Id} 36:18: '?.' needs a value on its left, but 'Math' is a type",
                $"{Binder.SafeCallNeedsValue.Id} 37:25: '?.' needs a value on its left, but 'System.Math' is a type",
                $"{Binder.SafeCallNeedsValue.Id} 38:20: '?.' needs a value on its left, but 'System' is a namespace",
                $"{Binder.SafeCallNeedsValue.Id} 39:21: '?.' needs a value on its left, but 'Counter' is a type",
                $"{Binder.SafeCallNeedsValue.Id} 40:9: '?.' needs a value on its left, but 'Math' is a type",
                $"{Binder.NullToNonNullable.Id} 43:23: 'null' cannot be converted to 'Int'; only a nullable type can hold it",
                $"{Binder.CannotAssignToMember.Id} 44:19: Cannot assign to 'String.subscript' because it has no setter",
                $"{Binder.CannotAssignToLet.Id} 45:8: Cannot assign to 'Inner' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.UndefinedIdentifier.Id} 45:16: The name 'missing' does not exist in the current context",
                $"{Binder.UnneededNullOperator.Id} 46:17: '?[' is not needed because a value of type 'String' is never null",
                $"{Binder.TypeMismatch.Id} 47:16: Cannot convert type 'Int?' to 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 48:14: Operator '+=' cannot be applied to operands of type 'Int' and 'String'",
                $"{Binder.IncrementOfSafeCall.Id} 49:13: '++' cannot be applied to a safe call; write 'a?.Level += 1'",
                $"{Binder.CannotChangeNullable.Id} 50:14: Cannot change 'c' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back",
                $"{Binder.UnneededNullOperator.Id} 51:17: '?.' is not needed because a value of type 'String' is never null",
                $"{Binder.ReferenceNeedsVariable.Id} 52:24: '&' needs a variable, and a safe call is not one",
                $"{Binder.MemberOfNullable.Id} 55:21: Cannot use 'Inner' on a value of type 'Logger?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.SubscriptOfNullable.Id} 56:5: Cannot index a value of type 'String?' because it may be null; use '?[', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.CannotIndex.Id} 57:13: A value of type 'Logger' cannot be indexed",
                $"{Binder.ExpressionHasNoValue.Id} 58:14: An expression of type 'Unit' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 59:14: An expression of type 'Unit' does not produce a value",
                $"{Binder.SafeCallNeedsValue.Id} 60:9: '?[' needs a value on its left, but 'Math' is a type",
                $"{Binder.CannotChangeNullable.Id} 64:5: Cannot change 'c' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back",
                $"{Binder.CannotChangeNullable.Id} 65:5: Cannot change 'c' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back",
                $"{Binder.CannotChangeNullable.Id} 66:5: Cannot change 'box?.Item' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back",
                $"{Binder.CannotChangeNullable.Id} 67:5: Cannot change 'box?.Item' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', change the copy and assign it back",
                $"{Binder.IncrementOfSafeCall.Id} 70:5: '--' cannot be applied to a safe call; write 'box?.Level -= 1'",
                $"{Binder.IncrementOfSafeCall.Id} 71:15: '++' cannot be applied to a safe call; check for null first",
            ]
        },
        {
            "errors/overridden-equality.silk",
            [
                $"{Binder.EqualsWithoutHashCode.Id} 3:19: 'NoHash' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes",
                $"{Binder.EqualsWithoutHashCode.Id} 6:19: 'NoHashEither' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes",
                $"{Binder.EqualsWithoutHashCode.Id} 13:19: 'Derived' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes",
                $"{Binder.OverridesNoSignature.Id} 17:19: 'Equals(Any)' overrides nothing; 'Any' declares 'Equals(Any?)'",
                $"{Binder.OverridesNoSignature.Id} 18:19: 'CompareTo(Any)' overrides nothing; 'IComparable' declares 'CompareTo(Any?)'",
                $"{Binder.MissingOverride.Id} 21:10: 'Equals' must be marked 'override' because it overrides 'Any.Equals'",
                $"{Binder.MissingOverrideOfInterfaceMember.Id} 22:10: 'CompareTo' must be marked 'override' because it implements 'IComparable.CompareTo'",
                $"{Binder.MembersNotImplemented.Id} 24:7: 'LeftOut' does not implement 'IComparable.CompareTo(Any?): Int'",
            ]
        },
        {
            "errors/nullable-equality.silk",
            [
                $"{Binder.UndefinedBinaryOperator.Id} 16:14: Operator '==' cannot be applied to operands of type 'Int?' and 'String?'",
                $"{Binder.UndefinedBinaryOperator.Id} 17:14: Operator '!=' cannot be applied to operands of type 'Int?' and 'String'",
                $"{Binder.UndefinedBinaryOperator.Id} 18:13: Operator '==' cannot be applied to operands of type 'Point?' and 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 19:14: Operator '==' cannot be applied to operands of type 'Tile?' and 'Dot?'",
                $"{Binder.OperandsRequireExplicitConversion.Id} 21:14: Operator '==' cannot be applied to operands of type 'UInt32?' and 'Int?' because signed and unsigned integers do not mix; convert one operand explicitly",
                $"{Binder.UndefinedBinaryOperator.Id} 23:12: Operator '===' cannot be applied to operands of type 'String?' and 'String?'",
                $"{Binder.UndefinedBinaryOperator.Id} 24:12: Operator '===' cannot be applied to operands of type 'String?' and 'Nothing?'",
                $"{Binder.UndefinedBinaryOperator.Id} 25:10: Operator '!==' cannot be applied to operands of type 'Nothing?' and 'Int?'",
                $"{Binder.UndefinedBinaryOperator.Id} 26:13: Operator '===' cannot be applied to operands of type 'Point?' and 'Point?'",
                $"{Binder.UndefinedBinaryOperator.Id} 27:12: Operator '!==' cannot be applied to operands of type 'Any?' and 'Nothing?'",
                $"{Binder.UndefinedBinaryOperator.Id} 28:12: Operator '===' cannot be applied to operands of type 'Any?' and 'Tile?'",
                $"{Binder.UndefinedBinaryOperator.Id} 29:14: Operator '!==' cannot be applied to operands of type 'Tile?' and 'Dot?'",
                $"{Binder.UndefinedBinaryOperator.Id} 31:7: Operator '<' cannot be applied to operands of type 'Int' and 'Int?'",
                $"{Binder.UndefinedBinaryOperator.Id} 32:14: Operator '>' cannot be applied to operands of type 'Int?' and 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 33:14: Operator '<=' cannot be applied to operands of type 'Int?' and 'Int?'",
                $"{Binder.UndefinedBinaryOperator.Id} 34:14: Operator '>=' cannot be applied to operands of type 'Int?' and 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 35:12: Operator '&&' cannot be applied to operands of type 'Bool?' and 'Bool'",
                $"{Binder.UndefinedBinaryOperator.Id} 36:11: Operator '||' cannot be applied to operands of type 'Bool' and 'Bool?'",
                $"{Binder.UndefinedUnaryOperator.Id} 38:5: Operator '--' cannot be applied to an operand of type 'Int?'",
                $"{Binder.UndefinedBinaryOperator.Id} 39:11: Operator '-=' cannot be applied to operands of type 'Int?' and 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 41:10: Operator '+=' cannot be applied to operands of type 'String?' and 'String'",
            ]
        },
        // Each is one error, and nothing follows from it.
        {
            "errors/nullable-references.silk",
            [
                $"{Binder.DefaultValueTypeMismatch.Id} 7:29: Default value of parameter 'text' of 'Default': cannot convert type 'String?' to 'String'",
                $"{Binder.TypeMismatch.Id} 8:32: Cannot convert type 'String?' to 'String'",
                $"{Binder.TypeMismatch.Id} 11:24: Cannot convert type 'String?' to 'String'",
                $"{Binder.TypeMismatch.Id} 13:12: Cannot convert type 'String?' to 'String'",
                $"{Binder.ArgumentTypeMismatch.Id} 14:10: Argument for parameter 'text' of 'Take': cannot convert type 'String?' to 'String'",
                $"{Binder.ArgumentTypeMismatch.Id} 15:13: Argument for parameter 'value' of 'TakeAny': cannot convert type 'String?' to 'Any'",
                $"{Binder.ArgumentTypeMismatch.Id} 16:12: Argument for parameter 'Name' of 'Holder': cannot convert type 'String?' to 'String'",
                $"{Binder.TypeMismatch.Id} 17:39: Cannot convert type 'String?' to 'String'",
                $"{Binder.TypeMismatch.Id} 18:20: Cannot convert type 'String?' to 'Any'",
                $"{Binder.NullToNonNullable.Id} 21:24: 'null' cannot be converted to 'String'; only a nullable type can hold it",
                $"{Binder.NullToNonNullable.Id} 22:12: 'null' cannot be converted to 'String'; only a nullable type can hold it",
                $"{Binder.NullToNonNullable.Id} 23:10: 'null' cannot be converted to 'String'; only a nullable type can hold it",
                $"{Binder.NullToNonNullable.Id} 24:16: 'null' cannot be converted to 'String'; only a nullable type can hold it",
                $"{Binder.TypeInferredFromNull.Id} 26:13: The type of 'x' cannot be inferred from 'null'; add a type annotation",
                $"{Binder.NullWithoutType.Id} 27:5: 'null' has no type; write a value here instead",
                $"{Binder.MemberOfNullable.Id} 28:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.MemberOfNullable.Id} 29:13: Cannot use 'Trim' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.SubscriptOfNullable.Id} 30:5: Cannot index a value of type 'String?' because it may be null; use '?[', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.UnassignedVariable.Id} 33:25: Variable 'unassigned' must be assigned before it is used",
                $"{Binder.TypeCannotBeNullable.Id} 37:21: 'Unit' cannot be made nullable",
                $"{Binder.OverloadsDifferOnlyInNull.Id} 39:6: Function 'Show' is already declared; overloads cannot differ only in whether a reference type is nullable",
                $"{Binder.CannotExtendType.Id} 41:16: Cannot extend 'Shape?' because no type can extend or implement a nullable type",
                $"{Binder.NullComparisonAlwaysSame.Id} 42:31: This comparison is always 'false' because a value of type 'Holder' is never null",
            ]
        },
        // The line break cuts off three strings, one inside the other; only the innermost is reported.
        {
            "errors/nested-unterminated-strings.silk",
            [
                $"{Lexer.UnterminatedString.Id} 2:22: Unterminated string literal",
                $"{Parser.ExpectedToken.Id} 3:1: Expected ')', got '}}'",
            ]
        },
        // A bracket that is never closed in a broken member or declaration hides nothing after it.
        {
            "errors/unclosed-bracket-in-member.silk",
            [
                $"{Parser.ExpectedName.Id} 1:6: Expected function name",
                $"{Parser.ExpectedMemberDeclaration.Id} 4:5: Expected member declaration",
                $"{Binder.TypeMismatch.Id} 5:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedName.Id} 6:10: Expected function name",
                $"{Binder.TypeMismatch.Id} 7:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedName.Id} 8:9: Expected property name",
                $"{Binder.TypeMismatch.Id} 9:18: Cannot convert type 'String' to 'Int'",
            ]
        },
        { "errors/print-too-many-args.silk", [$"{Binder.TooManyArguments.Id} 2:16: Too many arguments for 'Print': it takes 1"] },
        {
            "errors/struct-constructors.silk",
            [
                $"{Binder.DefaultRefersToLaterParameter.Id} 1:25: The default value of 'W' can refer only to parameters declared before it, not to 'H'",
                $"{Binder.SelfInConstructorDefault.Id} 2:38: The default value of constructor parameter 'H' cannot use 'self'",
                $"{Binder.SelfInConstructorDefault.Id} 2:62: The default value of constructor parameter 'Size' cannot use 'self'",
                $"{Binder.DefaultValueTypeMismatch.Id} 5:32: Default value of parameter 'Text' of 'Name': cannot convert type 'Int' to 'String'",
                $"{Binder.DuplicateOverload.Id} 8:6: Function 'Point(Int, Int)' is already declared; overloads must differ in parameter types",
            ]
        },
        {
            "errors/struct-bodies.silk",
            [
                $"{Binder.GetterChangesStruct.Id} 4:13: The getter of 'Double' cannot change the struct",
                $"{Binder.SetterMissingMutating.Id} 7:9: The setter of 'Double' changes the struct; mark it 'mutating'",
                $"{Binder.ModifierDoesNotApply.Id} 12:9: 'mutating' does not apply to a getter",
                $"{Binder.UnsupportedConstruct.Id} 13:9: An array property in a struct body is not yet supported by the compiler",
                $"{Binder.PropertyNotInitialized.Id} 14:9: Property 'Late' must be assigned by an initializer or an 'init' block",
                $"{Binder.UsedBeforeObjectAssigned.Id} 16:9: 'Report' cannot be used until property 'Late' is assigned",
                $"{Binder.CannotAssignToSelfInConstruction.Id} 17:9: Cannot assign to 'self' during construction",
                $"{Binder.ConstructorMustDelegate.Id} 19:5: A constructor of 'Meter' must call another one with ': self(...)' because 'Meter' has a primary constructor",
                $"{Binder.CannotChangeMember.Id} 21:20: Cannot change 'Half' because 'Meter.Reset' is not 'mutating'; mark it 'mutating' to allow changes",
                $"{Binder.StructContainsItself.Id} 24:21: Struct 'Nested' contains itself: Nested -> Nested; use a class for a recursive structure",
                $"{Binder.MutatingOutsideStruct.Id} 27:9: 'mutating' applies only to struct members",
                $"{Binder.MutatingOutsideStruct.Id} 28:5: 'mutating' applies only to struct members",
                $"{Binder.MutatingOutsideStruct.Id} 29:5: 'mutating' applies only to struct members",
                $"{Binder.MutatingOutsideStruct.Id} 30:5: 'mutating' applies only to struct members",
                $"{Binder.CannotChangeMember.Id} 36:11: Cannot change 'Half' because 'meter' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.InaccessibleMember.Id} 37:11: 'Copy' is private and cannot be used here",
            ]
        },
        {
            "errors/struct-conditionals.silk",
            [
                $"{Binder.IncompatibleBranchTypes.Id} 5:21: The branches of '? :' have incompatible types 'Point' and 'Size'",
                $"{Binder.IncompatibleBranchTypes.Id} 6:18: The branches of 'if' have incompatible types 'Point' and 'Size'",
                $"{Binder.IncompatibleBranchTypes.Id} 7:18: The branches of 'when' have incompatible types 'Point' and 'Size'",
                $"{Binder.UndefinedBinaryOperator.Id} 12:9: Operator '==' cannot be applied to operands of type 'Point' and 'Size'",
                $"{Binder.SubjectNotInRangeType.Id} 13:9: A subject of type 'Point' cannot be tested against a range of 'Int'",
            ]
        },
        {
            "errors/struct-equality.silk",
            [
                $"{Binder.UndefinedBinaryOperator.Id} 6:13: Operator '==' cannot be applied to operands of type 'Point' and 'Other'",
                $"{Binder.UndefinedBinaryOperator.Id} 7:13: Operator '!=' cannot be applied to operands of type 'Point' and 'Int'",
                $"{Binder.UndefinedBinaryOperator.Id} 8:13: Operator '<' cannot be applied to operands of type 'Point' and 'Point'",
                $"{Binder.UndefinedBinaryOperator.Id} 9:7: Operator '+' cannot be applied to operands of type 'Point' and 'Point'",
                $"{Binder.UndefinedBinaryOperator.Id} 10:13: Operator '===' cannot be applied to operands of type 'Point' and 'Point'",
                $"{Binder.UndefinedUnaryOperator.Id} 11:6: Operator '++' cannot be applied to an operand of type 'Point'",
            ]
        },
        // Each mistake in a header is one error, and uses of the struct in 'Use' report nothing.
        {
            "errors/struct-headers.silk",
            [
                $"{Parser.ExpectedType.Id} 1:15: Expected type, got '{{'",
                $"{Parser.ExpectedType.Id} 2:51: Expected type, got '{{'",
                $"{Parser.ExpectedTokenAfter.Id} 5:32: Expected ':' after parameter name",
                $"{Parser.ExpectedType.Id} 6:21: Expected type, got 'ref'",
                $"{Parser.ExpectedToken.Id} 11:5: Expected ')', got 'let'",
                $"{Binder.DuplicateOverload.Id} 15:6: Function 'Main()' is already declared; overloads must differ in parameter types",
                $"{Binder.UndefinedIdentifier.Id} 23:11: The name 'missing' does not exist in the current context",
            ]
        },
        {
            "errors/struct-interfaces.silk",
            [
                $"{Binder.SuperOutsideClassReachesOnlyDefaults.Id} 6:55: In an interface, 'super' reaches only the defaults of interfaces, and 'ToString' is a member of 'Any'",
                $"{Binder.DefaultChangesCopy.Id} 11:20: Calling the default 'Steps.Twice' would change a copy of 'Counter', because its 'Step' is 'mutating'; convert it to 'Steps' first and use that value, as in 'let s: Steps = self'",
                $"{Binder.DefaultChangesCopy.Id} 11:35: Calling the default 'Steps.Twice' would change a copy of 'Counter', because its 'Step' is 'mutating'; convert it to 'Steps' first and use that value, as in 'let s: Steps = self'",
                $"{Binder.SuperOutsideClassReachesOnlyDefaults.Id} 12:33: In a struct, 'super' reaches only the defaults of interfaces, and 'ToString' is a member of 'Any'",
                $"{Binder.SuperTypeNotListed.Id} 13:26: 'Counter' does not list 'Loud' as a base type, so 'super<Loud>' is not available",
                $"{Binder.MembersNotImplemented.Id} 15:8: 'Missing' does not implement 'Steps.Step(Int)' and 'Steps.Name: String'",
                $"{Binder.MissingOverrideOfInterfaceMember.Id} 16:21: 'Name' must be marked 'override' because it implements 'Steps.Name'",
                $"{Binder.MissingOverrideOfInterfaceMember.Id} 16:50: 'Step' must be marked 'override' because it implements 'Steps.Step'",
                $"{Binder.DefaultValueInOverride.Id} 17:83: Parameter 'by' cannot have a default value in an override; the overridden member declares the defaults",
                $"{Binder.OverrideReturnTypeMismatch.Id} 18:33: 'Name' returns 'Int', but 'Steps.Name' returns 'String'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.ListsOnlyInterfaces.Id} 19:18: 'Extends' can list only interfaces, and 'Base' is not an interface",
                $"{Binder.CannotCallMutatingMethod.Id} 23:13: Cannot call 'mutating' method 'Counter.Step' because 'counter' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.DefaultChangesCopy.Id} 24:13: Calling the default 'Steps.Twice' would change a copy of 'Counter', because its 'Step' is 'mutating'; convert it to 'Steps' first and use that value, as in 'let s: Steps = counter'",
                $"{Binder.CannotChangeMember.Id} 26:24: Cannot change 'N' because it belongs to a temporary copy",
                $"{Binder.TypeMismatch.Id} 27:22: Cannot convert type 'Counter' to 'Loud'",
                $"{Binder.DefaultValueChangesCopy.Id} 52:12: The default value of 'n' may change a copy of 'Ticket', because 'Ticket.Next' is 'mutating'; pass an argument for it",
                $"{Binder.DefaultChangesCopy.Id} 56:10: Calling the default 'Numbered.Restart' would change a copy of 'Tape', because its 'Rewind' is 'mutating'; convert it to 'Numbered' first and use that value, as in 'let n: Numbered = tape'",
            ]
        },
        // What the parser accepts or abandons in a struct is reported once, and uses of its name report nothing.
        {
            "errors/struct-invalid-forms.silk",
            [
                $"{Binder.StructContainsItself.Id} 1:33: Struct 'Node' contains itself: Node -> Node; use a class for a recursive structure",
                $"{Binder.StructContainsItself.Id} 4:18: Struct 'Outer' contains itself: Outer -> Middle -> Inner -> Outer; use a class for a recursive structure",
                $"{Binder.StructContainsItself.Id} 5:19: Struct 'Middle' contains itself: Middle -> Inner -> Outer -> Middle; use a class for a recursive structure",
                $"{Binder.StructContainsItself.Id} 6:30: Struct 'Inner' contains itself: Inner -> Outer -> Middle -> Inner; use a class for a recursive structure",
                $"{Binder.ModifierDoesNotApply.Id} 8:1: 'open' does not apply to a struct",
                $"{Binder.ModifierDoesNotApply.Id} 8:19: 'final' does not apply to a property",
                $"{Binder.ModifierDoesNotApply.Id} 8:41: 'override' does not apply to a constructor parameter without 'let' or 'var'",
                $"{Binder.StructListsOnlyInterfaces.Id} 8:64: A struct can list only interfaces after ':'",
                $"{Binder.TypeInStruct.Id} 9:11: A struct cannot contain the type 'Corner'; only classes can have nested types",
                $"{Binder.TypeInStruct.Id} 10:12: A struct cannot contain the type 'Side'; only classes can have nested types",
                $"{Binder.ModifierDoesNotApply.Id} 11:5: 'sealed' does not apply to a method",
                $"{Binder.ModifierDoesNotApply.Id} 12:5: 'abstract' does not apply to a method",
                $"{Binder.ModifierDoesNotApply.Id} 13:5: 'const' does not apply to a method",
                $"{Binder.TypeMismatch.Id} 13:31: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 14:5: Expected member declaration",
                $"{Binder.UnsupportedConstruct.Id} 16:43: Delegation with 'by' is not yet supported by the compiler",
                $"{Binder.OverridesNoMember.Id} 17:27: 'Held' overrides nothing; no base type of 'Plain' has a member named 'Held'",
                $"{Binder.ProtectedOutsideClass.Id} 17:38: 'protected' applies only to members of a class",
                $"{Parser.ExpectedName.Id} 19:25: Expected parameter name",
                $"{Parser.ExpectedTokenAfter.Id} 22:18: Expected ':' after parameter name",
                $"{Parser.ExpectedName.Id} 24:19: Expected parameter name",
                $"{Binder.ArgumentTypeMismatch.Id} 33:20: Argument for parameter 'x' of 'Shape': cannot convert type 'String' to 'Int'",
                $"{Binder.ModifierDoesNotApply.Id} 36:17: 'const' does not apply to a constructor parameter",
                $"{Binder.ModifierDoesNotApply.Id} 36:39: 'public' does not apply to a constructor parameter without 'let' or 'var'",
                $"{Binder.ModifierDoesNotApply.Id} 37:5: 'final' does not apply to a constructor",
                $"{Binder.ModifierDoesNotApply.Id} 38:5: 'open' does not apply to a subscript",
                $"{Binder.UnsupportedConstruct.Id} 38:5: A subscript is not yet supported by the compiler",
                $"{Binder.ProtectedOutsideClass.Id} 39:5: 'protected' applies only to members of a class",
                $"{Binder.ModifierDoesNotApply.Id} 41:15: 'mutating' does not apply to a constructor parameter",
                $"{Binder.ModifierDoesNotApply.Id} 41:39: 'mutating' does not apply to a constructor parameter without 'let' or 'var'",
            ]
        },
        {
            "errors/struct-generated-members.silk",
            [
                $"{Binder.MissingOverride.Id} 2:10: 'ToString' must be marked 'override' because it overrides 'Any.ToString'",
                $"{Binder.OverrideReturnTypeMismatch.Id} 3:34: 'GetHashCode' returns 'Long', but 'Any.GetHashCode' returns 'Int'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.OverridesNoSignature.Id} 4:19: 'Equals(Any)' overrides nothing; 'Any' declares 'Equals(Any?)'",
                $"{Binder.CommonMemberDeclared.Id} 5:10: 'Copy(Int, Int)' is defined for every struct and cannot be declared",
                $"{Binder.OverridesNoMember.Id} 6:19: 'Move' overrides nothing; no base type of 'Point' has a member named 'Move'",
                $"{Binder.PropertyNamedLikeCommonMember.Id} 9:18: A property cannot be named 'ToString', because every struct has a member with that name",
                $"{Binder.MutatingOverride.Id} 10:14: 'GetHashCode' cannot be 'mutating', because it is also called on values that may not change",
                $"{Binder.OverridesNoSignature.Id} 11:19: 'GetType(Int)' overrides nothing; 'Any' declares 'GetType()'",
                $"{Binder.UnknownArgumentName.Id} 16:25: 'Named.Copy' has no parameter named 'Z'",
                $"{Binder.CommonMemberDeclared.Id} 21:10: 'Equals(Same)' is defined for every struct and cannot be declared",
                $"{Binder.OverridesNoSignature.Id} 22:10: 'Equals(Any)' overrides nothing; 'Any' declares 'Equals(Any?)'",
                $"{Binder.CommonMemberDeclared.Id} 23:10: 'GetType()' is defined for every struct and cannot be declared",
                $"{Binder.CommonMemberDeclared.Id} 24:10: 'op_Equality(Same, Same)' is defined for every struct and cannot be declared",
                $"{Binder.CommonMemberDeclared.Id} 25:10: 'op_Inequality(Same, Same)' is defined for every struct and cannot be declared",
            ]
        },
        {
            "errors/struct-methods.silk",
            [
                $"{Binder.MemberNamedLikeItsType.Id} 1:18: A member cannot have the name of its type, 'Named'",
                $"{Binder.ConstructorParameterUsedInMember.Id} 4:34: 'rate' is only a constructor parameter; declare it with 'let' or 'var' to use it in members",
                $"{Binder.DuplicateSymbol.Id} 5:10: A symbol named 'Count' is already defined in this scope",
                $"{Binder.MethodClashesWithAccessor.Id} 6:10: Method 'get_Count' has the same signature as an accessor of property 'Count'",
                $"{Binder.MissingBody.Id} 7:10: 'Reset' must have a body",
                $"{Binder.DuplicateOverload.Id} 9:10: Function 'Counter.Add(Int)' is already declared; overloads must differ in parameter types",
                $"{Binder.MissingReturnValue.Id} 10:10: Function 'Counter.Next' must return a value of type 'Int'",
                $"{Binder.UnsupportedConstruct.Id} 11:18: A 'ref' parameter is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 11:27: A 'vararg' parameter is not yet supported by the compiler",
                $"{Binder.MissingBody.Id} 14:6: 'Forgotten' must have a body",
                $"{Binder.SelfOutsideMember.Id} 17:11: 'self' can be used only in a member of a type",
            ]
        },
        {
            "errors/struct-mutation.silk",
            [
                $"{Binder.RepeatedModifier.Id} 1:8: The modifier 'public' is repeated",
                $"{Binder.CannotCallMutatingMethod.Id} 4:9: Cannot call 'mutating' method 'Counter.Increment' because 'Counter.Next' is not 'mutating'; mark it 'mutating' to allow changes",
                $"{Binder.CannotChangeMember.Id} 5:16: Cannot change 'Count' because 'Counter.Next' is not 'mutating'; mark it 'mutating' to allow changes",
                $"{Binder.CannotChangeMember.Id} 7:20: Cannot change 'self' because 'Counter.Reset' is not 'mutating'; mark it 'mutating' to allow changes",
                $"{Binder.RepeatedModifier.Id} 8:14: The modifier 'mutating' is repeated",
                $"{Binder.CannotChangeMember.Id} 8:47: Cannot change 'Count' because a default value cannot change 'self'",
                $"{Binder.CannotAssignToLet.Id} 8:58: Cannot assign to 'Id' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.DuplicateOverload.Id} 9:19: Function 'Counter.Next()' is already declared; overloads must differ in parameter types",
                $"{Binder.SelfNeedsPlainAssignment.Id} 10:33: 'self' can only be assigned with '='",
                $"{Binder.MutatingOutsideStruct.Id} 13:1: 'mutating' applies only to struct members",
                $"{Binder.CannotChangeMember.Id} 16:7: Cannot change 'Count' because 'c' is a parameter; copy it into a 'var' first",
                $"{Binder.CannotCallMutatingMethod.Id} 17:7: Cannot call 'mutating' method 'Counter.Increment' because 'c' is a parameter; copy it into a 'var' first",
                $"{Binder.CannotChangeMember.Id} 22:11: Cannot change 'Count' because 'fixed' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotCallMutatingMethod.Id} 23:11: Cannot call 'mutating' method 'Counter.Increment' because 'fixed' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotAssignToLet.Id} 24:11: Cannot assign to 'Id' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotChangeMember.Id} 27:14: Cannot change 'Count' because 'Held' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotCallMutatingMethod.Id} 28:19: Cannot call 'mutating' method 'Counter.Increment' because it belongs to a copy returned by a call",
                $"{Binder.CannotChangeMember.Id} 29:36: Cannot change 'Count' because it belongs to a temporary copy",
                $"{Binder.UnassignedVariable.Id} 32:5: Variable 'later' must be assigned before it is used",
                $"{Binder.InvalidAssignmentTarget.Id} 33:5: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented",
            ]
        },
        // A property of an unknown type is reported once, however the struct is used.
        {
            "errors/struct-unknown-types.silk",
            [
                $"{Binder.UndefinedType.Id} 1:24: The type 'Product' could not be found",
                $"{Binder.UndefinedType.Id} 5:43: The type 'Customer' could not be found",
            ]
        },
        // The other members of a struct with a form that comes later are still checked.
        {
            "errors/struct-unsupported-forms.silk",
            [
                $"{Binder.UnsupportedConstruct.Id} 2:1: A 'local struct' is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 3:11: A generic struct is not yet supported by the compiler",
                $"{Binder.TypeMismatch.Id} 6:25: Cannot convert type 'String' to 'Int'",
                $"{Binder.UnsupportedConstruct.Id} 8:41: A 'vararg' parameter is not yet supported by the compiler",
                $"{Binder.CannotImplement.Id} 8:82: 'Label' cannot implement 'INotifyPropertyChanged.PropertyChanged' because Silk cannot declare events yet",
                $"{Binder.UnsupportedConstruct.Id} 9:9: An array property in a struct body is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 10:5: The modifier 'const' is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 11:5: A subscript is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 12:5: An 'operator' method is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 13:5: An 'infix' method is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 15:21: A 'ref' parameter is not yet supported by the compiler",
                $"{Binder.TypeMismatch.Id} 17:25: Cannot convert type 'String' to 'Int'",
                $"{Binder.ArgumentTypeMismatch.Id} 21:25: Argument for parameter 'Size' of 'Window': cannot convert type 'String' to 'Int'",
                $"{Binder.UnsupportedConstruct.Id} 28:5: A struct declared in a function is not yet supported by the compiler",
            ]
        },
        {
            "errors/super-init.silk",
            [
                $"{Binder.BaseConstructorCalledInHeader.Id} 3:27: 'ArgumentsInHeader' calls its base constructor with ': super(...)'; list 'Base' without parentheses",
                $"{Binder.BaseCallOutsideHeader.Id} 4:53: A base constructor is called in the header of a constructor: 'init(...) : super(...)'",
                $"{Binder.BaseCallOutsideHeader.Id} 5:44: A base constructor is called only in the header of a constructor or a class; write 'super.' and a member to use one of the base class",
                $"{Binder.BaseCallOutsideHeader.Id} 6:39: A base constructor is called in the header of a constructor: 'init(...) : super(...)'",
                $"{Binder.BaseCallWithPrimaryConstructor.Id} 7:48: A class with a primary constructor calls its base constructor in the class header, not with ': super(...)'",
                $"{Binder.BaseCallWithoutBaseClass.Id} 8:30: 'WithoutBase' has no base class whose constructor 'super(...)' could call",
                $"{Binder.BaseCallWithoutBaseClass.Id} 9:30: 'NeverABase' has no base class whose constructor 'super(...)' could call",
                $"{Binder.BaseCallMissing.Id} 10:24: The constructor must have ': super(...)' because 'Base' has no accessible constructor without arguments",
                $"{Binder.ArgumentTypeMismatch.Id} 11:41: Argument for parameter 'N' of 'Base': cannot convert type 'String' to 'Int'",
                $"{Binder.MissingArgument.Id} 12:42: No argument for parameter 'N' of 'Base'",
                $"{Binder.TooManyArguments.Id} 13:42: Too many arguments for 'Base': it takes 1",
                $"{Binder.SelfInBaseArguments.Id} 14:40: 'self' cannot be used in the arguments of the base constructor, which run before the object exists",
                $"{Binder.SelfInBaseArguments.Id} 15:57: 'Own' cannot be used in the arguments of the base constructor, which run before the object exists",
                $"{Binder.ReturnNotAllowed.Id} 16:49: 'return' is not allowed in the arguments of a base constructor",
                $"{Binder.CannotAssignToLet.Id} 17:53: Cannot assign to 'N' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.ConstructorLeavesPropertyUnassigned.Id} 18:39: This constructor must assign property 'P' on every path",
                $"{Binder.OverridableMemberInConstruction.Id} 19:34: Using 'Draw' during construction runs a subclass's override before the subclass's own properties are assigned",
                $"{Binder.BaseCallOutsideHeader.Id} 20:51: A base constructor is called in the header of a constructor: 'init(...) : super(...)'",
                $"{Binder.BaseCallOutsideHeader.Id} 21:40: A base constructor is called in the header of a constructor: 'init(...) : super(...)'",
                $"{Binder.UndefinedFunction.Id} 22:42: The function 'base' does not exist",
                $"{Binder.UndefinedIdentifier.Id} 22:67: The name 'base' does not exist in the current context",
            ]
        },
        {
            "errors/super.silk",
            [
                $"{Binder.AbstractMemberOfSuper.Id} 8:42: Cannot call 'Shape.Area' with 'super' because it is abstract",
                $"{Binder.AbstractMemberOfSuper.Id} 10:23: Cannot call 'Shape.Sides' with 'super' because it is abstract",
                $"{Binder.AbstractMemberOfSuper.Id} 11:28: Cannot call 'Shape.Sides' with 'super' because it is abstract",
                $"{Binder.SuperWithoutMember.Id} 12:28: 'super' must be followed by '.' and a member",
                $"{Binder.SuperWithoutMember.Id} 13:24: 'super' must be followed by '.' and a member",
                $"{Binder.SuperWithoutMember.Id} 14:19: 'super' must be followed by '.' and a member",
                $"{Binder.UnknownMember.Id} 15:28: The type 'Shape' has no member named 'Missing'",
                $"{Binder.SuperInDefaultValue.Id} 16:33: 'super' cannot be used in a default value",
                $"{Binder.SuperTypeNotListed.Id} 17:30: 'Square' does not list 'String' as a base type, so 'super<String>' is not available",
                $"{Binder.SuperTypeNotListed.Id} 18:27: 'Square' does not list 'Square' as a base type, so 'super<Square>' is not available",
                $"{Binder.UndefinedType.Id} 19:28: The type 'Circle' could not be found",
                $"{Binder.UnknownTypeLabel.Id} 20:26: There is no enclosing type named 'Circle'",
                $"{Binder.UnknownTypeLabel.Id} 20:47: There is no enclosing type named 'Shape'",
                $"{Binder.TypeLabelWithoutObject.Id} 22:29: 'Square' has no object here; a nested class does not hold an object of the class around it",
                $"{Binder.TypeLabelWithoutObject.Id} 22:50: 'Square' has no object here; a nested class does not hold an object of the class around it",
                $"{Binder.SuperOutsideMember.Id} 27:5: 'super' can only be used in a member of a class, struct or interface",
                $"{Binder.SelfOutsideMember.Id} 28:5: 'self' can be used only in a member of a type",
                $"{Binder.SuperOutsideMember.Id} 31:19: 'super' can only be used in a member of a class, struct or interface",
            ]
        },
        {
            "errors/structs.silk",
            [
                $"{Binder.DuplicateSymbol.Id} 3:8: A symbol named 'Twice' is already defined in this scope",
                $"{Binder.TypeNamedProgram.Id} 4:8: A type cannot be named 'Program', which is the .NET class that holds top-level functions and properties",
                $"{Binder.MissingArgument.Id} 13:12: No argument for parameter 'Y' of 'Point'",
                $"{Binder.TooManyArguments.Id} 14:17: Too many arguments for 'Point': it takes 2",
                $"{Binder.UnknownArgumentName.Id} 15:14: 'Point' has no parameter named 'Z'",
                $"{Binder.ParameterAlreadyGiven.Id} 16:14: Parameter 'X' of 'Point' is given more than one argument",
                $"{Binder.ArgumentTypeMismatch.Id} 17:11: Argument for parameter 'X' of 'Point': cannot convert type 'String' to 'Int'",
                $"{Binder.UnknownMember.Id} 20:13: The type 'Point' has no member named 'x'",
                $"{Binder.UnknownMember.Id} 21:20: The type 'Plain' has no member named 'x'",
                $"{Binder.NotCallable.Id} 22:7: 'X' is a property of type 'Int' and cannot be called",
                $"{Binder.TypeUsedAsValue.Id} 24:16: 'Point' is a type and cannot be used as a value",
                $"{Binder.MemberIsNotStatic.Id} 25:17: 'Point.X' is not static; use it through a value of type 'Point'",
            ]
        },
        // A syntax error does not hide a type error: both are reported, in source order.
        {
            "errors/syntax-and-type-error.silk",
            [
                $"{Binder.TypeMismatch.Id} 2:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.UnexpectedToken.Id} 7:1: Unexpected '}}'",
            ]
        },
        {
            "errors/property-write-back.silk",
            [
                $"{Binder.CannotChangeMember.Id} 19:16: Cannot change 'Count' because 'B' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotChangeMember.Id} 20:17: Cannot change 'Count' because 'Fixed' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotCallMutatingMethod.Id} 21:17: Cannot call 'mutating' method 'Counter.Increment' because 'Fixed' is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.CannotChangeMember.Id} 22:20: Cannot change 'Count' because property 'Computed' has no setter",
                $"{Binder.CannotCallMutatingMethod.Id} 23:20: Cannot call 'mutating' method 'Counter.Increment' because property 'Computed' has no setter",
                $"{Binder.CannotChangeMember.Id} 24:14: Cannot change 'Count' because it belongs to a copy returned by a call",
                $"{Binder.CannotCallMutatingMethod.Id} 25:14: Cannot call 'mutating' method 'Counter.Increment' because it belongs to a copy returned by a call",
                $"{Binder.CannotChangeMember.Id} 26:17: Cannot change 'X' because it belongs to a copy returned by a call",
            ]
        },
        // A bare 'return' ends at the end of its interpolation, but produces no value to insert.
        { "errors/return-in-interpolation.silk", [$"{Binder.ExpressionHasNoValue.Id} 2:17: An expression of type 'Nothing' does not produce a value"] },
        // Classes and interfaces that are not related have no common type and cannot be compared.
        {
            "errors/related-types.silk",
            [
                $"{Binder.AmbiguousCall.Id} 22:5: The call to 'Tag' is ambiguous between 2 overloads",
                $"{Binder.IncompatibleBranchTypes.Id} 23:13: The branches of 'if' have incompatible types 'Dog' and 'Cat'",
                $"{Binder.IncompatibleBranchTypes.Id} 24:15: The branches of '? :' have incompatible types 'Dog' and 'Cat'",
                $"{Binder.IncompatibleBranchTypes.Id} 25:13: The branches of 'when' have incompatible types 'Dog' and 'Cat'",
                $"{Binder.IncompatibleBranchTypes.Id} 26:15: The branches of '? :' have incompatible types 'Priced' and 'Labelled'",
                $"{Binder.TypeMismatch.Id} 27:32: Cannot convert type 'Dog' to 'Priced'",
                $"{Binder.TypeMismatch.Id} 28:46: Cannot convert type 'String' to 'Animal'",
                $"{Binder.UndefinedBinaryOperator.Id} 29:9: Operator '==' cannot be applied to operands of type 'Dog' and 'Cat'",
                $"{Binder.UndefinedBinaryOperator.Id} 30:12: Operator '!=' cannot be applied to operands of type 'Priced' and 'Labelled'",
                $"{Binder.UndefinedBinaryOperator.Id} 31:9: Operator '==' cannot be applied to operands of type 'Dog' and 'Priced'",
                $"{Binder.UndefinedBinaryOperator.Id} 32:16: Operator '==' cannot be applied to operands of type 'Dog' and 'Cat'",
                $"{Binder.UndefinedBinaryOperator.Id} 33:19: Operator '==' cannot be applied to operands of type 'Priced' and 'Labelled'",
                $"{Binder.UndefinedBinaryOperator.Id} 34:9: Operator '===' cannot be applied to operands of type 'Dog' and 'Cat'",
                $"{Binder.UndefinedBinaryOperator.Id} 35:9: Operator '===' cannot be applied to operands of type 'Dog' and 'Priced'",
                $"{Binder.UndefinedBinaryOperator.Id} 36:12: Operator '!==' cannot be applied to operands of type 'Priced' and 'Dog'",
                $"{Binder.UndefinedBinaryOperator.Id} 37:9: Operator '===' cannot be applied to operands of type 'Any' and 'Dog'",
            ]
        },
        {
            "errors/skipped-code.silk",
            [
                $"{Binder.UnassignedVariable.Id} 10:69: Variable 'n' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 11:69: Variable 'm' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 12:89: Variable 'k' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 13:72: Variable 'q' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 18:73: Variable 'n' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 19:78: Variable 'm' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 20:65: Variable 'k' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 21:61: Variable 'q' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 22:85: Variable 'r' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 27:73: Variable 'n' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 28:66: Variable 'm' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 29:64: Variable 'k' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 30:82: Variable 'q' must be assigned before it is used",
                $"{Binder.ConstructorLeavesPropertyUnassigned.Id} 37:5: This constructor must assign property 'B' on every path",
                $"{Binder.PropertyNotInitialized.Id} 41:9: Property 'A' must be assigned by an initializer or an 'init' block",
                $"{Binder.UnassignedVariable.Id} 43:86: Variable 'n' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 47:89: Variable 'n' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 48:91: Variable 'm' must be assigned before it is used",
                $"{Binder.UnassignedVariable.Id} 51:111: Variable 'n' must be assigned before it is used",
                $"{Binder.LetAlreadyAssigned.Id} 54:72: Cannot assign to 'n' because it is declared with 'let' and may already have been assigned",
                $"{Binder.UnassignedVariable.Id} 57:119: Variable 'q' must be assigned before it is used",
            ]
        },
        {
            "errors/smart-casts.silk",
            [
                $"{Binder.UnassignedVariable.Id} 11:8: Variable 's' must be assigned before it is used",
                $"{Binder.MemberOfNullable.Id} 11:28: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 20:42: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 21:43: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 22:43: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 23:51: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 25:26: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.CannotCallMutatingMethod.Id} 28:34: Cannot call 'mutating' method 'Counter.Up' because 'counter' is declared with 'let'; copy it into a 'var' first",
                $"{Binder.CannotChangeMember.Id} 28:48: Cannot change 'N' because 'counter' is declared with 'let'; copy it into a 'var' first",
                $"{Binder.UnknownMember.Id} 31:45: The type 'Any' has no member named 'Id'",
                $"{Binder.UnknownMember.Id} 32:75: The type 'Named' has no member named 'Area'",
                $"{Binder.TypeMismatch.Id} 35:33: Cannot convert type 'String' to 'Int'",
                $"{Binder.UnknownMember.Id} 36:25: The type 'Dog' has no member named 'Bark'",
            ]
        },
        {
            "errors/broken-null-tests.silk",
            [
                $"{Binder.ConditionMustBeBool.Id} 2:30: A condition must be of type 'Bool', not 'String?'",
                $"{Binder.UndefinedUnaryOperator.Id} 3:29: Operator '!' cannot be applied to an operand of type 'String?'",
                $"{Binder.UndefinedIdentifier.Id} 4:35: The name 'nil' does not exist in the current context",
                $"{Binder.UndefinedIdentifier.Id} 5:32: The name 'nil' does not exist in the current context",
                $"{Binder.UndefinedBinaryOperator.Id} 6:30: Operator '&&' cannot be applied to operands of type 'String?' and 'Bool'",
                $"{Binder.UndefinedBinaryOperator.Id} 7:32: Operator '||' cannot be applied to operands of type 'String?' and 'Bool'",
                $"{Binder.ConditionMustBeBool.Id} 10:28: A condition must be of type 'Bool', not 'String?'",
                $"{Binder.MemberOfNullable.Id} 10:49: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.UnknownMember.Id} 13:31: The type 'Int' has no member named 'HasValue'",
                $"{Binder.UnknownMember.Id} 14:35: The type 'Int' has no member named 'HasValue'",
                $"{Binder.UnknownMember.Id} 15:33: The type 'Int' has no member named 'HasValue'",
                $"{Binder.UnknownMember.Id} 15:46: The type 'Int' has no member named 'Value'",
                $"{Binder.MemberIsStatic.Id} 18:32: 'String.IsNullOrEmpty' is static; use it through the type 'String'",
                $"{Binder.MemberIsStatic.Id} 19:37: 'String.IsNullOrEmpty' is static; use it through the type 'String'",
                $"{Binder.UndefinedFunction.Id} 20:34: The function 'IsNullOrEmpty' does not exist",
                $"{Binder.UnknownMember.Id} 21:34: The type 'String' has no member named 'IsNull'",
                $"{Binder.MemberOfNullable.Id} 22:36: Cannot use 'Equals' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
            ]
        },
        {
            "errors/unknown-null-tests.silk",
            [
                $"{Binder.UndefinedIdentifier.Id} 6:8: The name 'nmae' does not exist in the current context",
                $"{Binder.UndefinedIdentifier.Id} 13:29: The name 'nmae' does not exist in the current context",
                $"{Binder.UndefinedIdentifier.Id} 20:17: The name 'nmae' does not exist in the current context",
                $"{Binder.UndefinedIdentifier.Id} 25:10: The name 'nmae' does not exist in the current context",
                $"{Binder.UndefinedIdentifier.Id} 33:9: The name 'nul' does not exist in the current context",
                $"{Binder.UnknownMember.Id} 39:15: The type 'Person' has no member named 'Nme'",
                $"{Binder.UndefinedIdentifier.Id} 45:24: The name 'ture' does not exist in the current context",
                $"{Parser.ExpectedToken.Id} 52:29: Expected '{{', got 'name'",
                $"{Binder.UndefinedIdentifier.Id} 60:8: The name 'nmae' does not exist in the current context",
                $"{Binder.MemberOfNullable.Id} 63:16: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.UndefinedIdentifier.Id} 64:8: The name 'nmae' does not exist in the current context",
                $"{Binder.UnknownMember.Id} 67:16: The type 'String' has no member named 'Lenght'",
                $"{Binder.UndefinedIdentifier.Id} 72:16: The name 'limt' does not exist in the current context",
                $"{Binder.MemberOfNullable.Id} 75:16: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.UnknownMember.Id} 79:32: The type 'DayOfWeek' has no member named 'Mnday'",
                $"{Binder.MemberOfNullable.Id} 82:16: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
            ]
        },
        {
            "errors/when-null.silk",
            [
                $"{Binder.MissingReturnValue.Id} 2:6: Function 'Covers' must return a value of type 'Int'",
                $"{Binder.WhenExpressionMissingElse.Id} 3:17: 'when' must have an 'else' branch when its value is used, unless its entries cover every value",
                $"{Binder.DuplicateWhenValue.Id} 8:27: 'null' is already covered by an earlier 'when' entry",
                $"{Binder.UndefinedBinaryOperator.Id} 8:45: Operator '==' cannot be applied to operands of type 'String' and 'Int'",
                $"{Binder.TypeTestNeverSucceeds.Id} 9:14: A value of type 'Int' can never be a 'String'",
                $"{Binder.UndefinedType.Id} 9:35: The type 'Missing' could not be found",
                $"{Binder.UndefinedBinaryOperator.Id} 9:63: Operator '+' cannot be applied to operands of type 'Int?' and 'Int'",
                $"{Binder.SubjectNotInRangeType.Id} 10:14: A subject of type 'Int?' cannot be tested against a range of 'Int'",
                $"{Binder.UnknownMember.Id} 14:43: The type 'Any' has no member named 'Length'",
                $"{Binder.MemberOfNullable.Id} 14:62: Cannot use 'ToString' on a value of type 'Any?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 15:41: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 16:55: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 18:60: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
            ]
        },
        {
            "errors/exceptions.silk",
            [
                $"{Binder.OnlyExceptionsCanBeThrown.Id} 6:19: Only an exception can be thrown; type 'String' does not convert to 'Exception'",
                $"{Binder.CaughtTypeMustBeException.Id} 9:16: The type of a 'catch' must be 'Exception' or a class derived from it, not 'Int'",
                $"{Binder.LetAlreadyAssigned.Id} 10:9: Cannot assign to 'n' because it is declared with 'let' and may already have been assigned",
                $"{Binder.CannotAssignToCatchVariable.Id} 12:9: Cannot assign to catch variable 'e'; catch variables are immutable",
                $"{Binder.MemberOfNullable.Id} 13:20: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.UnassignedVariable.Id} 15:12: Variable 'n' must be assigned before it is used",
                $"{Binder.TryWithoutHandler.Id} 24:5: 'try' must be followed by a 'catch' or 'finally' block",
                $"{Parser.ThrowWithoutException.Id} 34:9: 'throw' needs an exception",
                $"{Binder.OnlyExceptionsCanBeThrown.Id} 40:11: Only an exception can be thrown; type 'Nothing?' does not convert to 'Exception'",
            ]
        },
        {
            "errors/finally.silk",
            [
                $"{Binder.MemberOfNullable.Id} 14:24: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.JumpOutOfFinally.Id} 16:17: 'break' cannot leave a 'finally' block",
                $"{Binder.JumpOutOfFinally.Id} 23:21: 'continue' cannot leave a 'finally' block",
                $"{Binder.JumpOutOfFinally.Id} 25:21: 'return' cannot leave a 'finally' block",
                $"{Binder.UndefinedBinaryOperator.Id} 25:32: Operator '-' cannot be applied to operands of type 'String' and 'Int'",
                $"{Binder.UnassignedVariable.Id} 33:15: Variable 'n' must be assigned before it is used",
                $"{Binder.JumpOutOfFinally.Id} 47:9: 'return' cannot leave a 'finally' block",
                $"{Binder.UndefinedIdentifier.Id} 59:15: The name 'caught' does not exist in the current context",
            ]
        },
        {
            "errors/catch-headers.silk",
            [
                $"{Parser.ExpectedToken.Id} 7:13: Expected '{{', got '('",
                $"{Parser.ExpectedToken.Id} 12:26: Expected '{{', got 'when'",
                $"{Parser.CatchAfterFinally.Id} 19:7: 'catch' must come before 'finally'",
                $"{Binder.CaughtTypeMustBeException.Id} 24:16: The type of a 'catch' must be 'Exception' or a class derived from it, not 'Exception?'",
                $"{Parser.ThrowWithoutException.Id} 27:9: 'throw' needs an exception",
                $"{Binder.CatchNeverRuns.Id} 33:16: This 'catch' can never run because an earlier 'catch' handles 'Exception'",
                $"{Binder.UndefinedIdentifier.Id} 34:15: The name 'missing' does not exist in the current context",
            ]
        },
        {
            "errors/mistake-in-a-block-header.silk",
            [
                $"{Parser.ExpectedToken.Id} 7:11: Expected '{{', got '('",
                $"{Binder.UndefinedIdentifier.Id} 15:11: The name 'missing' does not exist in the current context",
                $"{Parser.ExpectedToken.Id} 23:11: Expected '{{', got '('",
                $"{Parser.ExpectedToken.Id} 31:11: Expected '{{', got 'let'",
                $"{Parser.ExpectedToken.Id} 39:30: Expected '{{', got '|'",
                $"{Parser.ExpectedTokenAfter.Id} 48:5: Expected ':' after 'catch' parameter name",
                $"{Parser.ExpectedTokenAfter.Id} 56:5: Expected ':' after 'catch' parameter name",
                $"{Parser.ExpectedToken.Id} 63:11: Expected '{{', got '('",
                $"{Binder.UndefinedIdentifier.Id} 67:11: The name 'missing' does not exist in the current context",
                $"{Parser.ExpectedToken.Id} 75:13: Expected '{{', got 'e'",
                $"{Parser.RepeatedFinally.Id} 87:5: A 'try' can have only one 'finally' block",
                $"{Parser.CatchAfterFinally.Id} 99:5: 'catch' must come before 'finally'",
                $"{Binder.UndefinedIdentifier.Id} 103:11: The name 'missing' does not exist in the current context",
                $"{Parser.UnexpectedToken.Id} 107:5: Unexpected 'catch'",
                $"{Binder.UndefinedIdentifier.Id} 111:11: The name 'missing' does not exist in the current context",
                $"{Parser.ExpectedToken.Id} 115:17: Expected '{{', got '5'",
                $"{Parser.ExpectedToken.Id} 119:13: Expected '{{', got 'false'",
                $"{Parser.ExpectedTokenAfter.Id} 123:12: Expected ')' after destructured names",
                $"{Binder.UndefinedIdentifier.Id} 127:11: The name 'missing' does not exist in the current context",
                $"{Parser.UnexpectedToken.Id} 131:5: Unexpected 'else'",
                $"{Binder.UndefinedIdentifier.Id} 135:11: The name 'missing' does not exist in the current context",
                $"{Binder.UndefinedIdentifier.Id} 139:11: The name 'missing' does not exist in the current context",
            ]
        },
        {
            "errors/one-mistake-in-exceptions.silk",
            [
                $"{Parser.MissingSeparator.Id} 9:19: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 13:32: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 18:20: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 25:7: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 31:12: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.ThrowWithoutException.Id} 42:9: 'throw' needs an exception",
                $"{Parser.ThrowWithoutException.Id} 48:9: 'throw' needs an exception",
                $"{Binder.UndefinedFunction.Id} 56:9: The function 'Excepton' does not exist",
                $"{Parser.UnexpectedToken.Id} 63:8: Unexpected 'catch'",
                $"{Parser.UnexpectedToken.Id} 70:5: Unexpected 'finally'",
                $"{Binder.ExpressionHasNoValue.Id} 76:10: An expression of type 'Nothing' does not produce a value",
                $"{Binder.UndefinedIdentifier.Id} 80:11: The name 'missing' does not exist in the current context",
                $"{Parser.ThrowWithoutException.Id} 86:14: 'throw' needs an exception",
                $"{Binder.UndefinedIdentifier.Id} 88:24: The name 'missing' does not exist in the current context",
                $"{Parser.ThrowWithoutException.Id} 92:16: 'throw' needs an exception",
                $"{Parser.ThrowWithoutException.Id} 94:17: 'throw' needs an exception",
                $"{Parser.ThrowWithoutException.Id} 97:19: 'throw' needs an exception",
                $"{Parser.ThrowWithoutException.Id} 104:25: 'throw' needs an exception",
                $"{Parser.ThrowWithoutException.Id} 106:21: 'throw' needs an exception",
            ]
        },
        {
            "errors/try-as-value.silk",
            [
                $"{Binder.IncompatibleBranchTypes.Id} 3:17: The branches of 'try' have incompatible types 'Int' and 'String'",
                $"{Binder.ExpressionHasNoValue.Id} 11:9: An expression of type 'Unit' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 13:17: An expression of type 'Nothing' does not produce a value",
                $"{Binder.UnreachableCode.Id} 18:5: Unreachable code",
                $"{Binder.MemberOfNullable.Id} 19:11: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.CaughtTypeMustBeException.Id} 20:16: The type of a 'catch' must be 'Exception' or a class derived from it, not 'Int'",
                $"{Binder.UndefinedIdentifier.Id} 21:9: The name 'missing' does not exist in the current context",
                $"{Binder.UndefinedBinaryOperator.Id} 23:11: Operator '+' cannot be applied to operands of type 'String?' and 'Int'",
                $"{Binder.UnassignedVariable.Id} 35:11: Variable 'n' must be assigned before it is used",
                $"{Binder.MemberOfNullable.Id} 36:22: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
            ]
        },
        {
            "errors/throw-as-value.silk",
            [
                $"{Binder.ExpressionHasNoValue.Id} 5:19: An expression of type 'Nothing' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 6:10: An expression of type 'Nothing' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 7:14: An expression of type 'Nothing' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 8:11: An expression of type 'Nothing' does not produce a value",
                $"{Binder.ExpressionHasNoValue.Id} 12:13: An expression of type 'Nothing' does not produce a value",
                $"{Binder.OnlyExceptionsCanBeThrown.Id} 16:27: Only an exception can be thrown; type 'String' does not convert to 'Exception'",
                $"{Binder.OnlyExceptionsCanBeThrown.Id} 17:63: Only an exception can be thrown; type 'Nothing?' does not convert to 'Exception'",
            ]
        },
        {
            "errors/nothing-functions.silk",
            [
                $"{Binder.FunctionMustNeverComplete.Id} 2:6: Function 'Falls' returns 'Nothing', so it must never complete",
                $"{Binder.FunctionMustNeverComplete.Id} 8:9: Function 'Leaves' returns 'Nothing', so it must never complete",
                $"{Binder.TypeMismatch.Id} 14:12: Cannot convert type 'Int' to 'Nothing'",
                $"{Binder.NothingIsOnlyAReturnType.Id} 21:18: 'Nothing' can be used only as the return type of a function",
                $"{Binder.NothingIsOnlyAReturnType.Id} 22:16: 'Nothing' can be used only as the return type of a function",
                $"{Binder.OverrideReturnTypeMismatch.Id} 31:27: 'Stop' returns 'Unit', but 'Failing.Stop' returns 'Nothing'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.OverrideReturnTypeMismatch.Id} 34:19: 'Go' returns 'Nothing', but 'Failing.Go' returns 'Unit'; an override returns the same type or a reference type that is a subtype of it",
                $"{Binder.MainInvalidReturnType.Id} 37:14: The entry point 'Main' must return 'Unit' or 'Int', not 'Nothing'",
            ]
        },
        {
            "errors/smart-casts-after-exit.silk",
            [
                $"{Binder.MemberOfNullable.Id} 4:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 6:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 8:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 10:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 12:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 14:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 20:20: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.UndefinedFunction.Id} 24:26: The function 'Missing' does not exist",
            ]
        },
        {
            "errors/smart-casts-exceptions.silk",
            [
                $"{Binder.MemberOfNullable.Id} 12:17: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 22:17: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 34:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 47:15: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MissingReturnValue.Id} 51:6: Function 'Search' must return a value of type 'Int'",
                $"{Binder.MemberOfNullable.Id} 73:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 78:17: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
                $"{Binder.UnreachableCode.Id} 84:5: Unreachable code",
            ]
        },
        {
            "errors/smart-casts-assertions.silk",
            [
                $"{Binder.MemberOfNullable.Id} 6:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.UnknownMember.Id} 10:7: The type 'Any' has no member named 'Bark'",
                $"{Binder.MemberOfNullable.Id} 11:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 14:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 16:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 18:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
                $"{Binder.MemberOfNullable.Id} 24:20: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
            ]
        },
        {
            "errors/smart-casts-properties.silk",
            [
                $"{Binder.MemberOfNullable.Id} 5:46: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 9:57: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 16:48: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 17:50: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 18:50: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 19:58: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 20:48: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 21:38: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 23:52: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 25:58: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 34:70: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 38:60: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 39:41: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
                $"{Binder.MemberOfNullable.Id} 40:74: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'",
            ]
        },
        {
            "errors/type-tests.silk",
            [
                $"{Binder.TypeTestNeverSucceeds.Id} 8:9: A value of type 'String' can never be a 'Int'",
                $"{Binder.TypeTestNeverSucceeds.Id} 9:9: A value of type 'Dog' can never be a 'Cat'",
                $"{Binder.TypeTestNeverSucceeds.Id} 10:9: A value of type 'Dog' can never be a 'Cat'",
                $"{Binder.TypeTestNeverSucceeds.Id} 11:9: A value of type 'Cat' can never be a 'Shape'",
                $"{Binder.TypeTestNeverSucceeds.Id} 12:11: A value of type 'Shape' can never be a 'Cat'",
                $"{Binder.TypeTestNeverSucceeds.Id} 13:11: A value of type 'Point' can never be a 'Shape'",
                $"{Binder.TypeTestNeverSucceeds.Id} 14:11: A value of type 'Shape' can never be a 'Point'",
                $"{Binder.TypeTestAlwaysSame.Id} 16:9: The result of this test is always 'true'",
                $"{Binder.TypeTestAlwaysSame.Id} 17:7: The result of this test is always 'false'",
                $"{Binder.CastBetweenNumbers.Id} 19:8: 'as' does not convert numbers; use 'ToInt()' to convert 'Long' to 'Int'",
                $"{Binder.CastBetweenNumbers.Id} 20:7: 'as' does not convert numbers; use 'ToLong()' to convert 'Int' to 'Long'",
                $"{Binder.TestedTypeHasNoValues.Id} 21:10: 'Unit' cannot follow 'is' because it has no values to test for",
                $"{Binder.TestedTypeHasNoValues.Id} 22:10: 'Nothing' cannot follow 'as' because it has no values to test for",
                $"{Binder.TestedTypeHasNoNestedType.Id} 23:14: 'Dog' has no nested type 'Name'; use '(... as Dog).Name' to read the member",
                $"{Binder.TestedTypeHasNoNestedType.Id} 24:14: 'Dog' has no nested type 'Bark'; use '(... as Dog).Bark' to read the member",
                $"{Binder.CastBetweenNumbers.Id} 25:8: 'as?' does not convert numbers; use 'ToInt()' to convert 'Long' to 'Int'",
                $"{Binder.TypeTestNeverSucceeds.Id} 26:9: A value of type 'Dog' can never be a 'Cat'",
                $"{Binder.TypeTestNeverSucceeds.Id} 27:7: A value of type 'Int' can never be a 'String'",
                $"{Binder.DuplicateWhenValue.Id} 30:9: 'is Dog' is already covered by an earlier 'when' entry",
                $"{Binder.TypeTestNeverSucceeds.Id} 31:9: A value of type 'Animal' can never be a 'Point'",
                $"{Binder.WhenConditionNeedsSubject.Id} 33:12: An 'is' condition needs a 'when' subject to test",
                $"{Binder.MissingReturnValue.Id} 36:6: Function 'Missing' must return a value of type 'Int'",
                $"{Binder.TypeTestAlwaysSame.Id} 36:38: The result of this test is always 'true'",
                $"{Binder.WhenExpressionMissingElse.Id} 37:34: 'when' must have an 'else' branch when its value is used, unless its entries cover every value",
                $"{Binder.TestedTypeHasNoNestedType.Id} 39:39: 'Dog' has no nested type 'Name'; test for 'Dog' and use '(... as Dog).Name' to read the member",
            ]
        },
        // What is wrong with a property is reported at its declaration, and its uses report only what they do wrong themselves.
        {
            "errors/top-level-properties.silk",
            [
                $"{Binder.TopLevelPropertyWithoutInitializer.Id} 1:5: Top-level property 'Missing' must have an initializer",
                $"{Binder.TopLevelPropertyWithoutInitializer.Id} 2:5: Top-level property 'Checked' must have an initializer",
                $"{Binder.MissingPropertyType.Id} 4:5: Property 'Unknown' must have a type annotation because it has no initializer",
                $"{Binder.TopLevelPropertyUsedBeforeInitialized.Id} 5:13: 'Second' cannot be used in this initializer because it is not initialized yet",
                $"{Binder.TopLevelPropertyUsedBeforeInitialized.Id} 6:19: 'Second' cannot be used in this initializer because it is not initialized yet",
                $"{Binder.PropertyTypeCannotBeInferred.Id} 7:5: The type of 'Loop' cannot be inferred because its initializer depends on it; add a type annotation",
                $"{Binder.ReturnTypeCannotBeInferred.Id} 8:6: The return type of 'Around' cannot be inferred because its body depends on it; add a return type annotation",
                $"{Binder.ReturnNotAllowed.Id} 9:33: 'return' is not allowed in a property initializer",
                $"{Binder.DuplicateSymbol.Id} 11:6: A symbol named 'Named' is already defined in this scope",
                $"{Binder.MethodClashesWithAccessor.Id} 14:6: Function 'get_Early' has the same signature as an accessor of property 'Early'",
                $"{Binder.ProtectedOutsideClass.Id} 15:1: 'protected' applies only to members of a class",
                $"{Binder.UnsupportedConstruct.Id} 16:1: The modifier 'const' is not yet supported by the compiler",
                $"{Binder.MutatingOutsideStruct.Id} 17:1: 'mutating' applies only to struct members",
                $"{Binder.SetterNotLessVisible.Id} 19:5: The setter of 'Shown' must be less visible than the property, which is 'internal', or have no visibility of its own; remove 'internal'",
                $"{Binder.ShowsLessVisibleType.Id} 21:12: 'Open' is 'public' but shows the type 'Hidden', which is 'internal'",
                $"{Binder.CannotAssignToMember.Id} 24:5: Cannot assign to 'Double' because it has no setter",
                $"{Binder.CannotAssignToLet.Id} 25:5: Cannot assign to 'Named' because it is declared with 'let'; declare it with 'var' to allow changes",
                $"{Binder.NotCallable.Id} 27:5: 'Guarded' is a property of type 'Int' and cannot be called",
                $"{Binder.ReferenceNeedsVariable.Id} 28:24: '&' needs a variable, and a property is not one",
            ]
        },
        // Text that continues a type's header abandons the type, whose uses report nothing. Junk on a later line does not.
        {
            "errors/text-after-type-header.silk",
            [
                $"{Parser.UnexpectedToken.Id} 2:21: Unexpected 'extends'",
                $"{Parser.UnexpectedToken.Id} 5:21: Unexpected '('",
                $"{Parser.ExpectedMemberDeclaration.Id} 9:25: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 13:5: Expected member declaration",
                $"{Binder.TypeMismatch.Id} 14:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.UnexpectedToken.Id} 17:1: Unexpected 'foo'",
                $"{Binder.UnknownMember.Id} 22:12: The type 'Kept' has no member named 'F'",
                $"{Binder.UnknownMember.Id} 23:18: The type 'Kept' has no member named 'F'",
            ]
        },
        // Text after an accessor breaks its property, and a 'let' or 'var' on a parameter declares none. The members after them are bound.
        {
            "errors/broken-accessor-or-parameter.silk",
            [
                $"{Parser.ExpectedMemberDeclaration.Id} 3:19: Expected member declaration",
                $"{Parser.ExpectedName.Id} 5:10: Expected parameter name",
                $"{Parser.ExpectedName.Id} 7:12: Expected parameter name",
                $"{Binder.TypeMismatch.Id} 8:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 14:13: Expected member declaration",
                $"{Parser.ExpectedName.Id} 16:13: Expected parameter name",
                $"{Binder.TypeMismatch.Id} 18:22: Cannot convert type 'String' to 'Int'",
                $"{Parser.UnexpectedToken.Id} 22:15: Unexpected '5'",
                $"{Parser.ExpectedName.Id} 24:8: Expected parameter name",
                $"{Binder.UnknownMember.Id} 34:11: The type 'Int' has no member named 'Missing'",
            ]
        },
        // A broken line after a property may be an accessor of it, so nothing is reported about a missing initializer
        // or setter. The type and the initializer of the property are still checked, and so are its uses.
        {
            "errors/broken-accessor-on-its-own-line.silk",
            [
                $"{Parser.ExpectedName.Id} 3:14: Expected function name",
                $"{Parser.ExpectedMemberDeclaration.Id} 6:9: Expected member declaration",
                $"{Binder.PropertyNotInitialized.Id} 7:9: Property 'Named' must be assigned by an initializer or an 'init' block",
                $"{Parser.ExpectedMemberDeclaration.Id} 8:13: Expected member declaration",
                $"{Binder.TypeMismatch.Id} 9:22: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 10:9: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 14:9: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 16:11: Expected member declaration",
                $"{Parser.UnexpectedToken.Id} 20:5: Unexpected '['",
                $"{Binder.TopLevelPropertyWithoutInitializer.Id} 21:5: Top-level property 'Other' must have an initializer",
                $"{Parser.ExpectedDeclarationAfterModifiers.Id} 22:8: Expected declaration after modifiers",
            ]
        },
        // Two members or declarations on a line without a ';' are one error, and both are bound. A type without a body
        // may lack more than the ';', so it is abandoned, and its uses report nothing.
        {
            "errors/missing-separators.silk",
            [
                $"{Parser.MissingSeparator.Id} 1:29: Consecutive members on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 2:30: Consecutive members on a line must be separated by ';' or a newline",
                $"{Binder.TypeMismatch.Id} 2:56: Cannot convert type 'Int' to 'String'",
                $"{Parser.ExpectedMemberDeclaration.Id} 3:15: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 3:32: Expected member declaration",
                $"{Parser.MissingSeparator.Id} 4:21: Consecutive declarations on a line must be separated by ';' or a newline",
                $"{Parser.UnexpectedToken.Id} 4:41: Unexpected ';'",
                $"{Parser.MissingSeparator.Id} 5:31: Consecutive members on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 6:12: Consecutive declarations on a line must be separated by ';' or a newline",
            ]
        },
        // So does text that starts with a 'let', a modifier or another declaration, up to the end of the type's body. A
        // declaration on a later line is bound, and the type before it stays as it is.
        {
            "errors/declaration-after-type-header.silk",
            [
                $"{Parser.UnexpectedToken.Id} 1:9: Unexpected 'let'",
                $"{Parser.UnexpectedToken.Id} 4:10: Unexpected 'let'",
                $"{Parser.UnexpectedToken.Id} 5:13: Unexpected 'private'",
                $"{Parser.MissingSeparator.Id} 11:13: Consecutive members on a line must be separated by ';' or a newline",
                $"{Binder.TypeMismatch.Id} 12:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.MissingSeparator.Id} 14:13: Consecutive declarations on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 15:13: Consecutive declarations on a line must be separated by ';' or a newline",
                $"{Binder.TypeMismatch.Id} 17:18: Cannot convert type 'String' to 'Int'",
                $"{Binder.TooManyArguments.Id} 27:10: Too many arguments for 'Kept': it takes 0",
            ]
        },
        // In a function, the '{' on the line after a broken header is the body of what the header declares.
        {
            "errors/body-after-broken-local-header.silk",
            [
                $"{Parser.ExpectedTokenAfter.Id} 2:16: Expected ':' after parameter name",
                $"{Parser.MissingSeparator.Id} 7:13: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 12:14: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Binder.TypeMismatch.Id} 17:22: Cannot convert type 'String' to 'Int'",
            ]
        },
        // Text after a property or function on its line abandons it, and its uses report nothing. Junk on a later line
        // does not: the property keeps its type, but nothing says that it must be assigned.
        {
            "errors/text-after-declaration.silk",
            [
                $"{Parser.ExpectedMemberDeclaration.Id} 2:16: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 3:11: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 4:16: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 5:20: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 6:14: Expected member declaration",
                $"{Binder.TypeMismatch.Id} 7:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 12:20: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 13:24: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 15:9: Expected member declaration",
                $"{Parser.UnexpectedToken.Id} 19:7: Unexpected 'Int'",
                $"{Parser.UnexpectedToken.Id} 20:12: Unexpected '{{'",
                $"{Parser.UnexpectedToken.Id} 21:10: Unexpected '-'",
                $"{Binder.MissingBody.Id} 22:6: 'Late' must have a body",
                $"{Parser.UnexpectedToken.Id} 23:1: Unexpected '-'",
                $"{Parser.MissingSeparator.Id} 28:13: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 29:20: Consecutive statements on a line must be separated by ';' or a newline",
            ]
        },
        // A keyword used as a name is one error, and is the name. Everything else is bound.
        {
            "errors/keyword-as-name.silk",
            [
                $"{Parser.ExpectedName.Id} 3:10: Expected function name",
                $"{Parser.KeywordAsName.Id} 5:9: 'class' is a keyword; write '`class`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 6:9: 'func' is a keyword; write '`func`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 7:12: 'func' is a keyword; write '`func`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 10:9: 'class' is a keyword; write '`class`' to use it as a name",
                $"{Binder.TypeMismatch.Id} 12:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.KeywordAsName.Id} 15:9: 'init' is a keyword; write '`init`' to use it as a name",
                $"{Binder.ConstructorLeavesPropertyUnassigned.Id} 17:5: This constructor must assign property 'A' on every path",
                $"{Parser.KeywordAsName.Id} 19:6: 'let' is a keyword; write '`let`' to use it as a name",
                $"{Parser.ExpectedName.Id} 20:5: Expected property name",
                $"{Parser.KeywordAsName.Id} 21:8: 'class' is a keyword; write '`class`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 21:20: 'init' is a keyword; write '`init`' to use it as a name",
                $"{Binder.TypeMismatch.Id} 21:38: Cannot convert type 'String' to 'Int'",
                $"{Binder.TypeMismatch.Id} 26:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedName.Id} 30:10: Expected function name",
                $"{Parser.ExpectedToken.Id} 31:14: Expected '(', got 'subscript'",
            ]
        },
        // Its uses are part of the same error.
        {
            "errors/keyword-as-name-uses.silk",
            [
                $"{Parser.KeywordAsName.Id} 2:7: 'out' is a keyword; write '`out`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 3:9: 'in' is a keyword; write '`in`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 4:9: 'set' is a keyword; write '`set`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 6:10: 'get' is a keyword; write '`get`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 6:14: 'is' is a keyword; write '`is`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 9:16: 'self' is a keyword; write '`self`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 17:5: 'where' is a keyword; write '`where`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 18:5: 'self' is a keyword; write '`self`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 20:6: 'when' is a keyword; write '`when`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 20:11: 'object' is a keyword; write '`object`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 20:24: 'private' is a keyword; write '`private`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 21:9: 'if' is a keyword; write '`if`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 26:9: 'ref' is a keyword; write '`ref`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 28:9: 'as' is a keyword; write '`as`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 31:5: 'while' is a keyword; write '`while`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 34:9: 'open' is a keyword; write '`open`' to use it as a name",
                $"{Parser.KeywordAsName.Id} 37:9: 'is' is a keyword; write '`is`' to use it as a name",
                $"{Binder.TypeMismatch.Id} 44:18: Cannot convert type 'String' to 'Int'",
            ]
        },
        // A name in backticks changes no other error, and each mistake is one error.
        {
            "errors/keyword-in-backticks.silk",
            [
                $"{Parser.KeywordAsName.Id} 6:8: 'else' is a keyword; write '`else`' to use it as a name",
                $"{Parser.ExpectedName.Id} 9:9: Expected property name",
                $"{Parser.UnexpectedToken.Id} 10:8: Unexpected '['",
                $"{Parser.ExpectedType.Id} 11:23: Expected type, got '['",
                $"{Parser.KeywordAsName.Id} 15:35: 'let' is a keyword; write '`let`' to use it as a name",
                $"{Parser.UnexpectedToken.Id} 20:8: Unexpected '='",
            ]
        },
        // A keyword after '.' is a member name, and starts no declaration. The members after it are bound.
        {
            "errors/keyword-after-dot.silk",
            [
                $"{Parser.ExpectedToken.Id} 2:26: Expected '(', got '.'",
                $"{Parser.ExpectedToken.Id} 3:19: Expected '{{', got '='",
                $"{Parser.ExpectedToken.Id} 4:26: Expected '(', got '.'",
                $"{Binder.TypeMismatch.Id} 5:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 6:5: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 10:24: Expected member declaration",
                $"{Parser.UnexpectedToken.Id} 12:10: Unexpected 'a'",
                $"{Parser.UnexpectedToken.Id} 13:10: Unexpected 'a'",
                $"{Parser.UnexpectedToken.Id} 14:10: Unexpected 'self'",
                $"{Parser.UnexpectedToken.Id} 15:10: Unexpected 'a'",
                $"{Binder.TypeMismatch.Id} 22:18: Cannot convert type 'String' to 'Int'",
            ]
        },
        // An 'init' later on the line of a broken constructor starts none, but one on the next line, or right after
        // the body or a ';', does.
        {
            "errors/init-in-broken-constructor.silk",
            [
                $"{Parser.ExpectedToken.Id} 2:22: Expected 'self' or 'super', got 'init'",
                $"{Parser.ExpectedToken.Id} 3:19: Expected '{{', got '='",
                $"{Parser.ExpectedToken.Id} 4:19: Expected '{{', got '='",
                $"{Parser.ExpectedToken.Id} 5:20: Expected '{{', got '-'",
                $"{Parser.ExpectedName.Id} 6:10: Expected function name",
                $"{Parser.ExpectedToken.Id} 7:27: Expected 'self' or 'super', got 'private'",
                $"{Parser.ExpectedToken.Id} 8:33: Expected 'self' or 'super', got 'Foo'",
                $"{Binder.TypeMismatch.Id} 9:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedToken.Id} 11:5: Expected 'self' or 'super', got 'init'",
                $"{Binder.ConstructorMustDelegate.Id} 11:5: A constructor of 'A' must call another one with ': self(...)' because 'A' has a primary constructor",
                $"{Parser.ExpectedToken.Id} 12:29: Expected 'self' or 'super', got 'init'",
                $"{Binder.ConstructorMustDelegate.Id} 12:41: A constructor of 'A' must call another one with ': self(...)' because 'A' has a primary constructor",
                $"{Parser.ExpectedToken.Id} 13:27: Expected '{{', got '='",
                $"{Binder.ConstructorMustDelegate.Id} 13:38: A constructor of 'A' must call another one with ': self(...)' because 'A' has a primary constructor",
                $"{Binder.TypeMismatch.Id} 17:18: Cannot convert type 'String' to 'Int'",
            ]
        },
        // The name of a broken declaration is no 'let', hides no backing field and may be what an assignment means.
        {
            "errors/names-of-broken-declarations.silk",
            [
                $"{Parser.UnexpectedToken.Id} 1:11: Unexpected 'x'",
                $"{Parser.ExpectedToken.Id} 2:11: Expected '(', got ':'",
                $"{Binder.TypeMismatch.Id} 6:17: Cannot convert type 'String' to 'Int'",
                $"{Binder.PropertyNotInitialized.Id} 11:9: Property 'Down' must be assigned by an initializer or an 'init' block",
                $"{Parser.ExpectedName.Id} 12:14: Expected parameter name",
                $"{Binder.CannotAssignToLet.Id} 18:5: Cannot assign to 'field' because it is declared with 'let'; declare it with 'var' to allow changes",
            ]
        },
        // The type before the name, as in C#, gives only the syntax errors. Other errors are still reported.
        {
            "errors/type-before-name.silk",
            [
                $"{Parser.ExpectedMemberDeclaration.Id} 2:12: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 3:13: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 4:13: Expected member declaration",
                $"{Parser.ExpectedToken.Id} 5:14: Expected '(', got 'Sum'",
                $"{Binder.TypeMismatch.Id} 6:25: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 9:12: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 10:14: Expected member declaration",
                $"{Parser.UnexpectedToken.Id} 14:9: Unexpected 'Limit'",
                $"{Parser.ExpectedDeclarationAfterModifiers.Id} 15:8: Expected declaration after modifiers",
                $"{Parser.ExpectedToken.Id} 16:16: Expected '(', got 'Numbers'",
                $"{Parser.ExpectedName.Id} 17:5: Expected property name",
                $"{Parser.MissingSeparator.Id} 19:13: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.UnexpectedToken.Id} 20:5: Unexpected 'const'",
                $"{Binder.TooManyArguments.Id} 26:13: Too many arguments for 'A': it takes 0",
            ]
        },
        // A broken local function hides the others of its name where it is visible, and only there.
        {
            "errors/broken-local-function.silk",
            [
                $"{Binder.TooManyArguments.Id} 5:22: Too many arguments for 'A.Size': it takes 0",
                $"{Parser.ExpectedTokenAfter.Id} 6:21: Expected ':' after parameter name",
                $"{Binder.TooManyArguments.Id} 13:10: Too many arguments for 'G': it takes 1",
                $"{Parser.ExpectedTokenAfter.Id} 14:14: Expected ':' after parameter name",
                $"{Parser.ExpectedToken.Id} 17:18: Expected '(', got 'H'",
                $"{Binder.TooManyArguments.Id} 20:7: Too many arguments for 'H': it takes 0",
            ]
        },
        // So does a declaration without its keyword. One written like a function with the name of its type may be a constructor.
        {
            "errors/modifier-without-keyword.silk",
            [
                $"{Parser.ExpectedMemberDeclaration.Id} 2:13: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 3:12: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 4:12: Expected member declaration",
                $"{Binder.TypeMismatch.Id} 6:25: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 10:12: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 11:12: Expected member declaration",
                $"{Binder.PropertyNotInitialized.Id} 14:9: Property 'N' must be assigned by an initializer or an 'init' block",
                $"{Parser.ExpectedMemberDeclaration.Id} 15:12: Expected member declaration",
                $"{Parser.ExpectedDeclarationAfterModifiers.Id} 17:9: Expected declaration after modifiers",
                $"{Parser.ExpectedDeclarationAfterModifiers.Id} 18:8: Expected declaration after modifiers",
                $"{Parser.UnexpectedToken.Id} 22:5: Unexpected 'private'",
                $"{Binder.TooManyArguments.Id} 27:7: Too many arguments for 'S': it takes 0",
            ]
        },
        // So does a member with a word of another language, such as 'fun', or with only a name and a type.
        {
            "errors/member-without-silk-keyword.silk",
            [
                $"{Parser.ExpectedMemberDeclaration.Id} 2:5: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 6:5: Expected member declaration",
                $"{Binder.TypeMismatch.Id} 12:25: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 16:5: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 20:5: Expected member declaration",
                $"{Binder.UnknownMember.Id} 32:19: The type 'Point' has no member named 'Z'",
            ]
        },
        // Such declarations at the top level and in a function declare their names too.
        {
            "errors/declarations-without-silk-keyword.silk",
            [
                $"{Parser.UnexpectedToken.Id} 1:1: Unexpected 'fun'",
                $"{Parser.MissingSeparator.Id} 6:9: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 7:9: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Parser.MissingSeparator.Id} 8:12: Consecutive statements on a line must be separated by ';' or a newline",
                $"{Binder.TypeMismatch.Id} 11:18: Cannot convert type 'String' to 'Int'",
                $"{Parser.UnexpectedToken.Id} 12:1: Unexpected 'fun'",
            ]
        },
        // A misspelled or foreign modifier may be any, so only what does not depend on it is reported besides.
        {
            "errors/unknown-modifier.silk",
            [
                $"{Parser.UnexpectedToken.Id} 1:1: Unexpected 'opne'",
                $"{Parser.ExpectedMemberDeclaration.Id} 2:5: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 7:5: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 9:5: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 10:5: Expected member declaration",
                $"{Binder.TypeMismatch.Id} 10:33: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 14:5: Expected member declaration",
                $"{Binder.UnknownMember.Id} 21:19: The type 'Counter' has no member named 'Total'",
            ]
        },
        // An interface member that a broken one may implement is not missing, and the others still are.
        {
            "errors/broken-implementations.silk",
            [
                $"{Binder.UndefinedType.Id} 6:31: The type 'Unknown' could not be found",
                $"{Parser.ExpectedMemberDeclaration.Id} 9:14: Expected member declaration",
                $"{Binder.MembersNotImplemented.Id} 11:8: 'Flag' does not implement 'Shape.Name: String'",
                $"{Binder.UndefinedType.Id} 16:27: The type 'Unknown' could not be found",
                $"{Parser.ExpectedType.Id} 19:15: Expected type, got '='",
                $"{Binder.MembersNotImplemented.Id} 21:7: 'Disc' does not implement 'Shape.Area(Int): Int'",
                $"{Binder.TypeMismatch.Id} 28:21: Cannot convert type 'String' to 'Int'",
                $"{Binder.UndefinedType.Id} 34:33: The type 'Unknown' could not be found",
                $"{Binder.TypeMismatch.Id} 42:21: Cannot convert type 'String' to 'Int'",
                $"{Binder.UndefinedType.Id} 47:44: The type 'Unknown' could not be found",
                $"{Binder.TypeMismatch.Id} 51:21: Cannot convert type 'String' to 'Int'",
                $"{Binder.UndefinedType.Id} 54:24: The type 'Lost' could not be found",
                $"{Binder.UndefinedType.Id} 58:39: The type 'Unknown' could not be found",
                $"{Binder.TypeMismatch.Id} 60:22: Cannot convert type 'String' to 'Int'",
            ]
        },
        // So does any token before the name that cannot start one, and each name of a list.
        {
            "errors/stray-token-before-name.silk",
            [
                $"{Lexer.InvalidCharacter.Id} 2:9: Invalid character '$'",
                $"{Parser.ExpectedName.Id} 3:9: Expected property name",
                $"{Binder.TypeMismatch.Id} 4:25: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedName.Id} 7:10: Expected function name",
                $"{Parser.ExpectedMemberDeclaration.Id} 10:10: Expected member declaration",
                $"{Parser.ExpectedName.Id} 12:8: Expected struct name",
                $"{Parser.ExpectedName.Id} 15:5: Expected property name",
                $"{Parser.ExpectedName.Id} 16:6: Expected function name",
                $"{Parser.ExpectedName.Id} 20:9: Expected property name",
                $"{Binder.TooManyArguments.Id} 27:7: Too many arguments for 'F': it takes 0",
            ]
        },
        // One before the whole declaration leaves it bound, also a bracket that does not close.
        {
            "errors/stray-token-before-declaration.silk",
            [
                $"{Parser.ExpectedMemberDeclaration.Id} 2:5: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 3:5: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 5:5: Expected member declaration",
                $"{Binder.TypeMismatch.Id} 5:27: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedMemberDeclaration.Id} 6:5: Expected member declaration",
                $"{Parser.UnexpectedToken.Id} 9:1: Unexpected '?.'",
                $"{Parser.UnexpectedToken.Id} 10:1: Unexpected '.'",
                $"{Parser.UnexpectedToken.Id} 11:1: Unexpected '('",
                $"{Parser.UnexpectedToken.Id} 12:1: Unexpected '['",
                $"{Binder.TooManyArguments.Id} 16:11: Too many arguments for 'A.Sum': it takes 0",
            ]
        },
        // So does one before a local. A bracket that does not close takes the statements after it.
        {
            "errors/stray-token-before-local.silk",
            [
                $"{Parser.UnexpectedToken.Id} 2:5: Unexpected ')'",
                $"{Parser.UnexpectedToken.Id} 3:5: Unexpected '@'",
                $"{Lexer.InvalidCharacter.Id} 4:5: Invalid character '$'",
                $"{Lexer.InvalidCharacter.Id} 5:5: Invalid character '#'",
                $"{Binder.TypeMismatch.Id} 5:20: Cannot convert type 'String' to 'Int'",
                $"{Parser.UnexpectedToken.Id} 11:7: Unexpected 'let'",
                $"{Parser.UnexpectedToken.Id} 16:5: Unexpected '['",
                $"{Parser.UnexpectedToken.Id} 21:6: Unexpected 'let'",
            ]
        },
        // One between the modifiers and the keyword leaves the declaration unknown, so its uses are not reported.
        {
            "errors/stray-token-after-modifiers.silk",
            [
                $"{Parser.ExpectedMemberDeclaration.Id} 2:13: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 3:18: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 4:14: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 5:13: Expected member declaration",
                $"{Parser.ExpectedDeclarationAfterModifiers.Id} 8:9: Expected declaration after modifiers",
                $"{Binder.TooManyArguments.Id} 13:11: Too many arguments for 'A.Sum': it takes 0",
            ]
        },
        // The keyword of a type before the name of one declares nothing, so the errors in its uses are reported.
        {
            "errors/type-keyword-before-type.silk",
            [
                $"{Parser.ExpectedType.Id} 2:12: Expected type, got 'class'",
                $"{Parser.ExpectedType.Id} 3:15: Expected type, got 'struct'",
                $"{Parser.ExpectedType.Id} 4:15: Expected type, got 'class'",
                $"{Binder.TypeMismatch.Id} 5:24: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedType.Id} 8:8: Expected type, got 'class'",
            ]
        },
        // A word that Silk does not have leaves the declaration after it bound, such as 'static', also with other modifiers around it.
        {
            "errors/word-that-is-no-modifier.silk",
            [
                $"{Parser.ExpectedMemberDeclaration.Id} 2:12: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 3:13: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 4:12: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 5:12: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 6:5: Expected member declaration",
                $"{Parser.ExpectedMemberDeclaration.Id} 7:16: Expected member declaration",
                $"{Parser.ExpectedToken.Id} 8:17: Expected '(', got 'Int'",
                $"{Binder.TypeMismatch.Id} 9:25: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedDeclarationAfterModifiers.Id} 11:8: Expected declaration after modifiers",
                $"{Parser.ExpectedDeclarationAfterModifiers.Id} 12:8: Expected declaration after modifiers",
                $"{Parser.UnexpectedToken.Id} 13:1: Unexpected 'static'",
                $"{Parser.ExpectedName.Id} 17:9: Expected property name",
                $"{Parser.UnexpectedToken.Id} 18:5: Unexpected 'const'",
                $"{Binder.TooManyArguments.Id} 24:13: Too many arguments for 'A': it takes 0",
            ]
        },
        // After the body of a type, a 'let' or 'var' is no parameter of its unfinished list. It is declared and bound.
        {
            "errors/type-header-without-close-paren.silk",
            [
                $"{Parser.ExpectedToken.Id} 2:24: Expected ')', got '{{'",
                $"{Binder.TypeMismatch.Id} 4:23: Cannot convert type 'String' to 'Int'",
                $"{Parser.ExpectedToken.Id} 6:20: Expected ')', got '{{'",
                $"{Binder.TypeMismatch.Id} 9:18: Cannot convert type 'String' to 'Int'",
            ]
        },
        // Tokens that start no member are reported once, over the whole run.
        { "errors/type-body-junk.silk", [$"{Parser.ExpectedMemberDeclaration.Id} 2:5: Expected member declaration"] },
        // The block cut off in 'Main' does not swallow the function after it, which is still bound.
        {
            "errors/type-error-after-cut-off-block.silk",
            [
                $"{Lexer.UnterminatedString.Id} 2:28: Unterminated string literal",
                $"{Binder.TypeMismatch.Id} 7:18: Cannot convert type 'String' to 'Int'",
            ]
        },
        { "errors/undefined-function.silk", [$"{Binder.UndefinedFunction.Id} 2:5: The function 'Unknown' does not exist"] },
        // Diagnostics point at the real location of the undefined name.
        { "errors/undefined-variable.silk", [$"{Binder.UndefinedIdentifier.Id} 2:11: The name 'x' does not exist in the current context"] },
        // A local is not in scope before its declaration.
        { "errors/use-before-declaration.silk", [$"{Binder.UndefinedIdentifier.Id} 2:11: The name 'x' does not exist in the current context"] },
        // What a broken or unsupported declaration declares is not known, so its uses report nothing: a 'Main' that may
        // be the entry point, a type that may have the constructor called, and a 'when' that may cover every value.
        {
            "errors/uses-of-broken-declarations.silk",
            [
                $"{Parser.UnexpectedToken.Id} 1:13: Unexpected '-'",
                $"{Parser.ExpectedTokenAfter.Id} 4:24: Expected ':' after parameter name",
                $"{Parser.ExpectedTokenAfter.Id} 7:16: Expected ':' after parameter name",
                $"{Binder.UnsupportedConstruct.Id} 9:5: A nested enum is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 10:5: A nested object is not yet supported by the compiler",
                $"{Binder.UndefinedType.Id} 11:15: The type 'Bol' could not be found",
                $"{Binder.UndefinedType.Id} 16:24: The type 'Bol' could not be found",
                $"{Binder.TypeMismatch.Id} 21:57: Cannot convert type 'String' to 'Int'",
                $"{Binder.TypeMismatch.Id} 24:32: Cannot convert type 'Int' to 'String'",
                $"{Parser.ExpectedTokenAfter.Id} 31:19: Expected ':' after parameter name",
            ]
        },
        { "errors/vararg-after-colon.silk", [$"{Parser.ExpectedType.Id} 1:19: Expected type, got 'vararg'"] },
        // Each error is about one place: what a declaration shows, what its modifiers mean, or a use of what is hidden.
        {
            "errors/visibility.silk",
            [
                $"{Binder.ShowsLessVisibleType.Id} 6:15: 'Item' is 'public' but shows the type 'Counter', which is 'internal'",
                $"{Binder.SetterNotLessVisible.Id} 9:9: The setter of 'Tries' must be less visible than the property, which is 'protected'",
                $"{Binder.ShowsLessVisibleType.Id} 16:20: 'Copy' is 'public' but shows the type 'Key', which is 'private'",
                $"{Binder.ShowsLessVisibleType.Id} 16:26: 'Copy' is 'public' but shows the type 'Hidden', which is 'internal'",
                $"{Binder.ShowsLessVisibleType.Id} 17:10: 'Same' is 'public' but shows the type 'Hidden', which is 'internal'",
                $"{Binder.ProtectedOutsideClass.Id} 21:5: 'protected' applies only to members of a class",
                $"{Binder.OverrideVisibilityMismatch.Id} 22:5: 'ToString' must be 'public' like 'Any.ToString'",
                $"{Binder.ProtectedOutsideClass.Id} 24:1: 'protected' applies only to members of a class",
                $"{Binder.ModifiersCannotBeCombined.Id} 25:8: 'public' and 'private' cannot be combined",
                $"{Binder.ModifierDoesNotApply.Id} 28:5: 'private' does not apply to a local variable",
                $"{Binder.InaccessibleMember.Id} 29:10: 'Code' is private and cannot be used here",
                $"{Binder.ArgumentTypeMismatch.Id} 32:15: Argument for parameter 'code' of 'Safe.Open': cannot convert type 'String' to 'Double'",
                $"{Binder.InaccessibleMember.Id} 33:10: 'Peek' is protected and cannot be used here",
                $"{Binder.InaccessibleMember.Id} 34:19: 'Key' is private and cannot be used here",
                $"{Binder.InaccessibleMember.Id} 34:30: 'Key' is private and cannot be used here",
                $"{Binder.TooManyArguments.Id} 35:22: Too many arguments for 'Safe': it takes 0",
            ]
        },
        {
            "errors/dotnet-operators.silk",
            [
                $"{Binder.UndefinedBinaryOperator.Id} 6:41: Operator '+' cannot be applied to operands of type 'StringBuilder' and 'String'",
                $"{Binder.UndefinedBinaryOperator.Id} 7:30: Operator '+' cannot be applied to operands of type 'DayOfWeek' and 'String'",
                $"{Binder.UndefinedBinaryOperator.Id} 9:15: Operator '+' cannot be applied to operands of type 'Any' and 'Int'",
                $"{Binder.UndefinedUnaryOperator.Id} 10:13: Operator '!' cannot be applied to an operand of type 'Any'",
                $"{Binder.UnsupportedConstruct.Id} 13:27: An operator of a .NET type is not yet supported by the compiler",
                $"{Binder.FunctionUsedAsValue.Id} 15:13: 'Math' is a function and must be called",
                $"{Binder.FunctionUsedAsValue.Id} 16:13: 'Print' is a function and must be called",
            ]
        },
        {
            "errors/static-calls.silk",
            [
                $"{Binder.TypeUsedAsValue.Id} 3:16: 'Math' is a type and cannot be used as a value",
                $"{Binder.TypeUsedAsValue.Id} 4:11: 'Math' is a type and cannot be used as a value",
                $"{Binder.UnknownMember.Id} 5:10: The type 'Math' has no member named 'Maximum'",
                $"{Binder.UnknownArgumentName.Id} 6:15: 'Math.Sqrt' has no parameter named 'x'",
                $"{Binder.MissingArgument.Id} 7:15: No argument for parameter 'd' of 'Math.Sqrt'",
                $"{Binder.TooManyArguments.Id} 8:20: Too many arguments for 'Math.Sqrt': it takes 1",
                $"{Binder.ExpressionHasNoValue.Id} 9:19: An expression of type 'Unit' does not produce a value",
                $"{Binder.UnsupportedConstruct.Id} 10:37: An operator of a .NET type is not yet supported by the compiler",
                $"{Binder.UnsupportedConstruct.Id} 11:11: 'Type.self' is not yet supported by the compiler",
                $"{Binder.MemberNeedsUnsupportedFeature.Id} 14:11: 'Tuple.Create' needs generic methods, which is not yet supported by the compiler",
                $"{Binder.MemberNeedsUnsupportedFeature.Id} 15:13: 'Console.CancelKeyPress' needs events, which is not yet supported by the compiler",
                $"{Binder.MemberNeedsUnsupportedFeature.Id} 16:12: 'String.Concat' needs separate arguments for 'params', which is not yet supported by the compiler",
                $"{Binder.UnusableMember.Id} 17:12: 'Buffer.MemoryCopy' cannot be used from Silk because it uses a pointer",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(RunningFixtures))]
    public Task RunningFixture_PrintsItsOutput(string fixture, string expectedOutput)
        => AssertRunsAsync(ReadFixture(fixture), expectedOutput);

    [Theory]
    [MemberData(nameof(FailingFixtures))]
    public void FailingFixture_ReportsItsDiagnostics(string fixture, string[] expectedDiagnostics)
        => AssertDiagnostics(ReadFixture(fixture), expectedDiagnostics);

    private static readonly string[] FixturesOnDisk =
    [
        .. Directory.GetFiles(FixturesDirectory, "*.silk", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(FixturesDirectory, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// Every fixture under <c>fixtures/</c>, as a path relative to it.
    /// </summary>
    public static TheoryData<string> Fixtures { get; } = new(FixturesOnDisk);

    [Fact]
    public void EveryFixture_RunsOrFailsUnderTest()
    {
        var underTest = RunningFixtures.Select(row => (string)row[0])
            .Concat(FailingFixtures.Select(row => (string)row[0]))
            .Order(StringComparer.Ordinal);

        Assert.Equal(underTest, FixturesOnDisk);
    }

    /// <summary>
    /// Each token of a fixture, whether it parses cleanly or not, is held by exactly one
    /// node of its syntax tree.
    /// </summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Fixture_GivesEveryTokenOneOwner(string fixture)
    {
        var source = SourceText.From(ReadFixture(fixture));

        var unit = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(source)).Parse();

        TokenOwnership.AssertEveryTokenHasOneOwner(source, unit);
    }

    [Fact]
    public void Parameters_HaveNamesInMetadata() => WithLoadedProgram(ReadFixture("parameters.silk"), program =>
    {
        Assert.Equal(["s"], ParameterNames(program, "Echo"));
        Assert.Equal(["label", "count", "flag"], ParameterNames(program, "Describe"));
        Assert.Empty(ParameterNames(program, "Main"));
    });

    /// <summary>
    /// Reads <paramref name="fixture"/>, a path relative to <c>fixtures/</c>.
    /// </summary>
    internal static string ReadFixture(string fixture) => File.ReadAllText(Path.Combine(FixturesDirectory, fixture));

    private static IEnumerable<string?> ParameterNames(Type program, string method)
        => program.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!.GetParameters().Select(parameter => parameter.Name);
}
