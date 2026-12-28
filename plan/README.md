# Silk Roadmap

Silk is built in **verticals**. A vertical is one language capability taken through every compiler phase: lexer → parser → binder → emitter → a program that runs. When it is done is in [workflow.md](../docs/agents/workflow.md#verticals).

Each vertical is a GitHub issue labelled [`vertical`](https://github.com/alexanderuv/silk-lang/issues?q=label%3Avertical). The issue holds the scope, a done-when program, known parser/grammar gaps, and links to the old milestone design notes. Dependencies are tracked as GitHub "blocked by" links. Track progress there; this file only indexes the verticals.

## Verticals

| # | Vertical | Issue | Depends on |
|---|----------|-------|------------|
| V1 | Core: primitives, operators, and functions | [#2](https://github.com/alexanderuv/silk-lang/issues/2) | none |
| V2 | Control flow | [#3](https://github.com/alexanderuv/silk-lang/issues/3) | V1 |
| V3 | Functions: named arguments, defaults, overloading (varargs moved to V14) | [#4](https://github.com/alexanderuv/silk-lang/issues/4) | V2 |
| V4 | Consuming .NET: imports, BCL types, and members | [#5](https://github.com/alexanderuv/silk-lang/issues/5) | V3 |
| V5 | Structs | [#6](https://github.com/alexanderuv/silk-lang/issues/6) | V4 |
| V6 | Classes and properties | [#7](https://github.com/alexanderuv/silk-lang/issues/7) | V5 |
| V7 | Inheritance and interfaces | [#8](https://github.com/alexanderuv/silk-lang/issues/8) | V6 |
| V8 | Null safety | [#9](https://github.com/alexanderuv/silk-lang/issues/9) | V7 |
| V9 | Error handling | [#10](https://github.com/alexanderuv/silk-lang/issues/10) | V4, V7, V8 |
| V10 | Generics | [#11](https://github.com/alexanderuv/silk-lang/issues/11) | V8, V9 |
| V11 | Lambdas and higher-order functions | [#12](https://github.com/alexanderuv/silk-lang/issues/12) | V10 |
| V12 | Sealed types, enums, and objects | [#13](https://github.com/alexanderuv/silk-lang/issues/13) | V10 |
| V13 | Extensions | [#14](https://github.com/alexanderuv/silk-lang/issues/14) | V10 |
| V14 | Standard library | [#15](https://github.com/alexanderuv/silk-lang/issues/15) | V11, V13 |
| V15 | Operators, subscripts, and destructuring | [#16](https://github.com/alexanderuv/silk-lang/issues/16) | V8, V10 |
| V16 | Delegation | [#17](https://github.com/alexanderuv/silk-lang/issues/17) | V11 |
| V17 | Exposing Silk to .NET: public API, attributes, async | [#18](https://github.com/alexanderuv/silk-lang/issues/18) | V7, V11 |
| V18 | Low-level value semantics: ref, local struct, stackalloc | [#19](https://github.com/alexanderuv/silk-lang/issues/19) | V5 |
| V19 | Multi-file projects and build integration | [#20](https://github.com/alexanderuv/silk-lang/issues/20) | V4 |
| V20 | Editor support (LSP) | [#21](https://github.com/alexanderuv/silk-lang/issues/21) | V19 |

V18 and V19 depend on less than their position suggests; pull them forward whenever they become useful.

### Grammar decisions

The parser and `grammar/silk.ebnf` disagreed in five places. Each is assigned to the first vertical that needs it, and must be settled there:

| Decision | Vertical |
|----------|----------|
| Range precedence | V2 (settled: ranges bind looser than `+`/`-`, as the grammar says) |
| `??` precedence | V8 (settled in [#189](https://github.com/alexanderuv/silk-lang/issues/189): `??` binds tighter than comparisons and looser than ranges) |
| Enum syntax | V12 |
| Subscript return-type syntax | V15 |
| `stackalloc` syntax | V18 |

## Current State (2026-12-27)

- **Lexer and parser:** broad coverage of the grammar. Each parse gap is listed in the vertical that needs it.
- **Binder and emitter:** V1 (core primitives, operators and functions) and V2 (control flow) are complete:
  - Top-level functions with parameters, `let`/`var` locals, return-type inference for expression bodies, and a validated `Main` (`Unit` or `Int` exit code).
  - All primitive types: `Int8`…`UInt64` (with `Int`/`Long`/`Byte`), `Float`, `Double`, `Bool`, `Char`, `String`, `Unit`, and the bottom type `Nothing`, which can be written only as the return type of a function.
  - Unary, arithmetic, comparison, equality and short-circuit logical operators through one type-driven operator table; exact-only implicit widening.
  - Assignment, compound assignment and `++`/`--` on `var` locals; a `let` without an initializer may be assigned once per path.
  - String templates (including raw strings), `String + value` concatenation, and one culture-invariant value-to-string conversion shared with `Print`.
  - `if`/`else` and `when` (with or without a subject; values, `in`/`!in` ranges, `Bool` exhaustiveness) as statements and as expressions, with branch-type unification; `while`, `do-while`, overflow-safe `for` over integer ranges, and labeled `break`/`continue`. Each block is a scope.
  - Flow analysis: reachability (missing returns, unreachable-code warnings), definite assignment, and single assignment of `let`.
- **V3 (functions)** is complete; its done-when program runs.
  - Parameters are `name: Type`; there are no external labels, so a label before the name is an ordinary syntax error. Calls take positional arguments, then named ones in any order, evaluated in source order.
  - Default arguments may be any expression, including earlier parameters. Each function with defaults gets a `$default` stub that computes them, so changing a default reaches callers without recompiling them. Constant defaults are also optional parameters C# can omit.
  - Overloads differ in parameter types. A call chooses by arity, defaults and argument names, then argument types, then specificity (an exact match beats a widening), and on a tie prefers the overload that fills no parameter from a default, and then a `T?` to a supertype of `T`; otherwise it is ambiguous.
  - The ternary `c ? a : b` is the inline conditional; `if` always takes braces. Only the selected branch is evaluated, and its type unifies the branches like an `if` expression's.
  - Lookup is levelled: built-ins sit outside the program's top-level functions, which shadow a built-in of the same name only for the calls they fit. A local or parameter whose value cannot be called hides no function of its name.
- **V4 (consuming .NET)** is complete; its done-when program runs.
  - Static methods are called through their type, also a built-in one: `Math.Max(3, 7)`, `Int.Parse("1")`. Each .NET member that needs a later vertical is an error that names the feature.
  - .NET objects are created with their constructors and their instance methods called on any value, including those of the built-in types: `System.Text.StringBuilder().Append("a").ToString()`, `5.ToString()`. A struct without a parameterless constructor has its zero value: `Guid()`.
  - Properties and fields are read and assigned, with `op=`, `++` and `--` too, and constants are read: `sb.Capacity = 100`, `sb.Length -= 2`, `Int.MaxValue`. What is before the dot is evaluated once. Changing a struct that a property holds stores it back: `rectangle.Location.X = 5`, `Int.TryParse(text, &window.Area.X)`.
  - A value may have the name of a type, as in C#. Before a dot, the member decides between a value and its own type, `DayOfWeek == DayOfWeek.Monday`, and a value of another type hides the type.
  - .NET indexers are read and assigned, and chosen by their arguments: `"abc"[1]`, `sb[i++] = c`, `matrix[1, 2] += 1f`. Changing a struct through one is not supported yet.
  - An array that .NET returns can be held, passed on, measured and indexed, and its elements assigned: `parts[i++] += "x"`. A struct in an element changes in place.
  - Optional arguments of .NET members can be left out. They take their default values, or what `[CallerMemberName]`, `[CallerLineNumber]` and `[CallerArgumentExpression]` ask for: `"a,b".Split(',')`. `[CallerFilePath]` is not filled in yet.
  - A call chooses among .NET overloads as C# does: the closest numeric type, the more derived class and the overload that needs no default win, and a method of the class itself comes before a better match in its base class. An override counts where the method was first declared, also one in a generic class, and a hidden method takes part only in the calls that the method hiding it does not fit. The conversion operators of C# types are never applied: `Decimal(5)`, not `5`.
  - An `in` or `ref readonly` parameter takes an argument without a marker: `Interlocked.Read(count)`. A variable is passed by reference, and any other value in a temporary.
  - A `ref` or `out` parameter takes a variable marked with `&`: `Int.TryParse("5", &n)`, `Interlocked.Increment(&counts[i])`. It can be a local, a field that is not read-only or an array element, of exactly the parameter's type. A call assigns the local passed to an `out` parameter, also a `let` that is not assigned yet. A parameter that may store null in it takes a `var` of type `T?`: `Uri.TryCreate(text, UriKind.Absolute, &link)` with `var link: Uri?`.
  - A member of a .NET struct runs on the `var` that holds it, so the struct keeps the change: `p.X = 9`, `spin.SpinOnce()`. On a `let`, a parameter, a read-only field or a call result, a method runs on a copy and an assignment is an error, unless the setter or its struct is marked `readonly`.
  - `import System.Text` makes the types of a namespace available, and `import System.Text.StringBuilder as SB` one type, under another name if it has an alias. A simple type name is looked up in levels: the file's own namespace, imported types, the built-in types, imported namespaces, and `System`.
  - `namespace Com.Example` puts the emitted `Program` in that namespace.
  - Every value converts to `Any`, which is `System.Object`, and an object to its base classes and interfaces: `let s: Stream = MemoryStream()`, `let c: IComparable = 5`. A number, struct or enum is boxed. Branches unify through these conversions, and of two overloads that fit an argument, the one whose parameter type is a subtype of the other's is chosen.
  - `Print`, templates and `+` give every .NET value one text, whatever the culture and the type it is held as: `Print(DayOfWeek.Monday)`, `"$date"`, `"" + sb`. A null reference is `null`. `Print` takes a conditional whose branches have no common type.
  - `==` and `!=` compare .NET values with `Equals`, and so does a value in `when`: `Guid() == Guid.Empty`, `when day { DayOfWeek.Monday -> ... }`. One operand's type may be a subtype of the other's, and null equals only null. `===` and `!==` compare the references of .NET objects. `==` on two arrays is not supported yet.
  - `ToInt()`, `ToUInt8()`, `ToDouble()` and the other conversion members convert any number to another numeric type. Integers keep their low bits, floating-point numbers stop at the limits of an integer type, and a literal that does not fit one is an error.
  - A .NET member has the types that its nullability annotations say: `Console.ReadLine()` is a `String?`, `"a".ToUpper()` a `String`, and a C# `string` parameter takes no null, but a `string?` or `int?` one does. An array whose elements may be null is an `Array<String?>`, and an `Array<String>` converts to it only as an argument of a .NET member or when it is assigned to one. What a member without annotations gives and takes may be null, so its `string` is a `String?`, and an error about it names the member.
  - `NInt` and `NUInt` are `System.IntPtr` and `System.UIntPtr`. They convert only through .NET's own members and have no operators but `==` and `!=` yet.
  - A type can be written with its full name, in annotations and expressions. `[Obsolete]` and `[Experimental]` types and members are reported where they are used.
  - A line that starts with `.` or `?.` continues the expression before it. `else ->` after an `if`, and `.Name ->` after the body of an entry, start a `when` entry.
  - Where the type is known, its name can be left out before a static member: `let d: DayOfWeek = .Monday`, `Plan(.Friday)`, `d == .Monday`, `let v: Version = .Parse("1.2")`, `when d { .Saturday, .Sunday -> 0; else -> 8 }`.
- **V5 (structs)** is complete; its done-when program runs.
  - `struct Point(let X: Int, var Y: Int)` declares a type with a constructor and a property for each `let` or `var` parameter. It can be created, stored, passed and returned, and its properties read, before or after its declaration.
  - A constructor parameter can have a default, which sees the parameters before it but not `self`: `struct Box(let W: Int, let H: Int = W)`. .NET sees literal defaults as optional parameters, and a constructor without parameters when all have defaults. The constructor and the top-level functions of its name are overloads of each other.
  - A struct can have methods, `func Sum(): Int = X + Y`, with overloads, defaults and inferred return types. In them `self` is the struct, and a name without it means a local or parameter, then a member, then a top-level function, then a built-in one.
  - A struct in a `var` changes through its `var` properties and its `mutating` methods: `c.Count += 1`, `c.Increment()`. Inside, only a `mutating` method can change `self`, also with `self = Counter(0)`. Any other change is an error that says why the struct cannot change there.
  - A struct inside a struct changes at every depth: `line.Start.X = 5`, `line.Start.Move(1)`. Outside, a copy is changed and stored back through the setter. In the body of a struct its properties are used in place, through their backing fields.
  - `==`, `!=`, `Equals` and `GetHashCode` compare structs by their properties, also when they are boxed: `Point(1, 2) == Point(1, 2)`. A struct converts to `Any`.
  - A struct prints its name and properties, also inside another struct or as `Any`: `Print(p)` shows `Point(X=1, Y=2)`. `override func ToString(): String`, `override func GetHashCode(): Int` and `override func Equals(other: Any?): Bool` replace the generated members everywhere.
  - `p.Copy(Y: 5)` returns a copy with some properties replaced, without running the constructor.
  - Structs are values of `if`, `when` and the ternary, and subjects of `when`: `when p { Point(0, 0) -> "origin"; else -> "elsewhere" }`. .NET methods take them as `Object`: `String.Format("{0}", p)`.
  - A struct is a sealed .NET value type whose properties have private backing fields.
  - A form of a struct that is invalid or comes later is reported once, at the construct, and the uses of its name report nothing more: a struct that contains itself, a nested type, a modifier that does not apply, a generic or `local` struct, a subscript, and a struct in a function.
  - Every assembly is marked as one of Silk, and the members that do not change their struct as `readonly`. The structs of another Silk assembly therefore keep their `mutating` methods, with the same errors, and `Point()` does not create a zero value there.
- **V6 (classes and properties)** is complete; its done-when program runs.
  - `class Person(let Name: String, var Age: Int)` declares a reference type. An object is shared by everything that holds it, and changes through a `let` binding too: `p.Age = 18`. A class has methods with overloads and defaults, like a struct, and `self` is the object.
  - The body of a class or a struct can have stored properties, `var Age: Int = 0`, and computed ones, `var IsAdult: Bool get() = Age >= 18`. Accessors have no braces around them, and `field` is the backing field in them. In a struct, a setter that changes it is marked `mutating`.
  - `init { }` blocks run in source order with the property initializers. `init(...)` declares more constructors, which can delegate in their header, `init(...) : self(...) { }`, and must when there is a primary constructor.
  - Every property is assigned before the object can be used, and a `let` property once, on every path. The errors name the property, or the member that was used too early.
  - Assigning a property runs its setter once, and `+=`, `++` and the like run its getter and its setter once each. A struct in such a property can change too: `box.Item.Count = 5` reads `Item`, changes the copy and stores it back through the setter. This works at every depth, and for .NET properties.
  - `let` and `var` work at the top level, with initializers that run in source order before `Main`, and with accessors. An initializer that uses a function which reads the property being initialized or a later one gets a warning, with the order that works if there is one.
  - Classes and structs can be nested in a class: `Outer.Inner`. An unqualified call tries locals first, then members, nested types of the classes around it, top-level declarations and built-ins.
  - `public`, `internal`, `protected` and `private` are enforced and mapped to .NET, also on a setter: `private set`. A top-level declaration is `internal` unless it says otherwise, and no declaration can show a type that is less visible than itself.
  - `===` compares references, and `==` calls `Equals`. An object converts to `Any`, and its text is the full .NET name of its class.
  - A class is a .NET class with .NET properties, and it is sealed unless it is `open` or `abstract`. Constructor defaults that are literals are optional to C#.
  - A modifier that does not apply is an error everywhere, on functions and locals too. Generic classes, generic functions, operators, subscripts, and classes in functions are reported once as not yet supported.
- **V7 (inheritance and interfaces)** is complete; its done-when program runs.
  - `class Dog(name: String) : Animal(name)` extends an `open` or `abstract` class, or a .NET class that is not sealed, and calls its constructor in the header. The object has the members of all its base classes and converts to each of them. Every other type is an error with the reason, and so is a class that extends itself.
  - In a class that has only `init(...)` constructors, each of them has `: super(...)` or `: self(...)` in its header: `class Dog : Animal { init(n: String) : super(n) { } }`. `: super(...)` may be left out when the base class has a constructor that needs no arguments. It is an error in a class with a primary constructor and in one without a base class, and `super.init(...)` as a statement is one everywhere.
  - The arguments of the base constructor run first, then it runs, then the initializers of the class, which can read inherited properties, and then the body of an `init(...)` constructor. The `init` blocks and those bodies can set an inherited C# `init` property. A use on `self` of a member that a subclass can override is a warning meanwhile, because the override runs before the subclass has its own properties.
  - A name in a class means a local, then a member of the class, then an inherited one, from the closest base class out, and then a top-level function or a built-in.
  - A call runs the override of the object's own class. A method is `open`, `abstract`, `override` or `final`; an override has the parameters and the visibility of the method it overrides, and the same return type or a reference type that is a subtype of it. `ToString()`, `GetHashCode()` and `Equals(other: Any?)` can be overridden in every class. A class that is not `abstract` and leaves an abstract method out is an error.
  - Properties are `open`, `abstract`, `override` or `final` too, and a stored one and a computed one can override each other. A stored override has a field of its own, and a `var` can override a `let`. The first assignment of an `open` property in a constructor stores in the field of its class, and every other one runs the setter of the override.
  - An override has the default values of the method it overrides, and may name its parameters differently. A named argument uses the names of the receiver's static type, and a call tries the overloads of the derived class first.
  - A member that would hide an inherited one is an error, also one of a .NET class: a method that cannot be overridden, a property of the same name, or a member of another kind. For `class Square(let W: Double) : Rect(W, W)` the error suggests a plain parameter.
  - `interface Shape : Named` declares abstract methods and properties and extends any number of interfaces. A class lists its base class and its interfaces in any order, and `override` implements their members. One member can implement those of several interfaces, also with a more specific type, and an inherited member counts whether it is open or not. An object converts to every interface it has, and a call through one runs the member of the object's class. An abstract class can leave members to its subclasses. An interface can extend two whose members no one member can implement, and a use that fits both of them is an error.
  - An interface method, or a computed `var`, can have a body, which every class with the interface inherits unless it or a base class has a member with the same parameters. A `private` one is only for the other members of the interface. An interface can override an inherited member, with a body or without one. A class or interface that inherits two bodies for a member, or one and an abstract member, must override it, unless one of the two overrides the other. An interface method can have default values, and a call on every implementation uses them.
  - A struct implements interfaces like a class: `struct Counter(var N: Int) : Steps { override mutating func Step() { N += 1 } }`. `c.Step()` changes `c`. The conversion `let s: Steps = c` copies the struct into an object, which `s.Step()` changes, and `s as Counter` copies it again. A default can be called on the struct itself, unless the struct implements a member that the default may call with a `mutating` one: the change would be lost with the copy that the default runs on, so that is an error. So is a call that leaves out an argument whose default value may change that copy.
  - `override func A.F()` implements a member of the interface `A` for `A` only, in a class, a struct or an interface, as C# explicit implementation does. `A` can be a .NET interface. `(c as A).F()` runs it, and `c.F()` means another member or is an error that says to convert. So one type can implement two interfaces that conflict. A subclass inherits the implementation through the interface, and can replace it when it lists the interface again.
  - `super.F()` runs the method of the nearest base class that has one, also for `ToString()` and .NET base classes, and `super.X` reads and assigns through the inherited accessors. Omitted arguments take their defaults. Without such a method, it runs the only body that an interface of the class has, and in a struct or an interface it always means such a body. `super<T>` names the base class or a listed interface, and `self@T` and `super@T` name the class or struct that the code is in. A `super` call of an abstract member is an error.
  - A `protected` member can be used in the subclasses of its class and in types nested in them, on `self`, `super` or an object of the subclass, also where the base class is in another Silk assembly or in .NET. On an object of the base type it is an error that names the type it needs. A .NET `protected internal` member is used like a `protected` one, and a `private protected` one cannot be used.
  - `is` and `!is` test an object for a class, an interface, a struct, a primitive or a .NET type, also as conditions of a `when`, and `as` casts it. A failed `as` throws `InvalidCastException`, or `NullReferenceException` for null. A test or cast that can never succeed is an error, a test that always has the same result a warning, and an `as` between two numeric types an error that names the conversion function.
  - Overloads, `if`, `when`, the ternary, `==` and `===` work across a class hierarchy. The overload with the most specific type is chosen, by the static type of the argument. Branches have the type that all of them convert to, such as `Animal` for a `Dog` and an `Animal`, and a `Dog` and a `Cat` need an expected type. `dog == animal` calls the `Equals` of `dog`. `===` is true for one object, whether it is held as its class, a base class or an interface. `==` between types that are not related is an error, and so is `===` when no object can have both types.
  - Generic and function types after `is` and `as` are reported once as not yet supported.
  - Classes and structs implement .NET interfaces such as `IDisposable`, interfaces extend them, and classes override the methods and properties of .NET classes: `class MyError(message: String, let Code: Int) : Exception(message) { override var Message: String get() = "${super.Message} ($Code)" }`. All the rules for Silk members apply. A call of an override may omit what the .NET method has a default value for, and the default members of a C# interface are inherited. A .NET member that Silk cannot declare yet, such as an event, an indexer, a generic method, or one with an `out` parameter, cannot be overridden, and a type cannot have an interface or an abstract base class that requires one. The error names the member and the reason.
  - Reported once as not yet supported are generic interfaces, in a class a member of `Any` on `super<I>` for an interface `I`, and on `super` a member of a .NET interface that another .NET interface gives a body. A member inherited from a generic .NET class implements an interface member, unless its signature uses a generic type or the class needs a bridge that would have to name the generic class.
- **V8 (null safety)** is complete; its done-when program runs.
  - `String?`, `Any?` and every other nullable reference type can be written for a local, parameter, return value, property and interface member, and holds a value or `null`. A `T` converts to `T?`, a `Square?` to `Shape?`, and everything to `Any?`, but a `T?` never to a type without `?`. A value that may be null has no members and no subscripts.
  - `Int?`, `DayOfWeek?`, `Point?` and every other nullable value type work in the same places, and are a `System.Nullable` in .NET, so .NET members with one can be used, overridden and implemented. A number widens through the `?`, and null stays null: an `Int` and an `Int?` convert to `Long?`. An error that only null causes says so in a note.
  - `a?.B` reads a property or field, or calls a method, if `a` is not null, and is null otherwise. It has the type of `B` with a `?`, and `a?.B.C` is an error. `a` runs once, and for null no argument or default value does. Before `?.`, the name of a type or a namespace is an error.
  - `a?.B?.C` stops at the first null, and `a?[i]` reads an element or uses a .NET indexer in the same way. A safe call is also a statement, and one of a method without a value has none: `a?.Log("x")`.
  - `a?.B = v`, `a?[i] = v` and the compound forms such as `a?.Count += f()` assign if `a` is not null, and otherwise evaluate neither `i` nor `v`. `v` must convert to the type of `B`. `a?.Count++` is an error that names `a?.Count += 1`, or a check for null where that would not compile.
  - A struct in a nullable value cannot be changed in place: for a `var c: Counter?`, `c?.Count = 5`, `c.Count = 5`, `c?.Increment()` and `c!!.Increment()` are errors that say to copy its value with `!!`, change the copy and assign it back. `box?.Item = c` replaces the whole struct.
  - `a ?? b` is `a`, or `b` if `a` is null, and `b` runs only then. The types unify as those of the branches of an `if` do, that of `a` without its `?`, so `count ?? 0` is an `Int` and `count ?? 5L` a `Long`. An expected type reaches both sides. Beside a `String`, an operand of any other type becomes its text: `age ?? "unknown"` and `any ?? "none"` are a `String`, and `age ?? name` a `String?` that is null when both are. In a conditional without an expected type, a branch that is `null` or may be null makes the result nullable: `c ? 1 : null` is an `Int?`.
  - A jump on the right of `??` leaves for null: after `let v = x ?? return`, `x ?? return -1`, `x ?? break` or `x ?? continue`, `v` is not null. It may be anywhere in an expression, and `x ?? return` is also a statement.
  - `a!!` is the value of `a` without the `?`, and throws `NullReferenceException` with the message `A value expected to be non-null was null.` for null. It can be a receiver, argument, operand or statement.
  - `null` takes the nullable type that its place expects. Where nothing gives it one, as in `let x = null` and `null.ToString()`, it is an error, and so are `Unit?` and `Nothing?`.
  - A null value prints as `null` in `Print`, templates and `String +`, and any other as it does without the `?`. The generated members of a struct work with nullable properties: null equals only null, and `p.Copy(Nick: null)` sets a property to null.
  - Parentheses around a type mean nothing, and `(Int?)?` is `Int?`.
  - `==` and `!=` compare values that may be null by their types without the `?`, and null equals only null: `count == 5`, `flag == true`, `name == other`, `x != null`. `===` and `!==` take nullable class and interface types and `null`. No other operator takes a value that may be null.
  - `x is T` is false for null, and `x is T?` is true. `x as T` throws `NullReferenceException` for null, and `x as T?` gives null. `x as? T` is a `T?`, and null when `x` is null or not a `T`. A value type is boxed without its `?`, so an `Int?` held as `Any?` is an `Int` or null. The errors of V7 for tests and casts compare the types without their `?`.
  - Classes and structs can override `Equals(other: Any?)`, which `==`, `when` and .NET's collections then use, and must override `GetHashCode` with it. They can implement `System.IComparable`, so that .NET can sort them. The usual body is `other is Point && other.X == X`.
  - Smart casts: after a test with `is`, `!is` or a comparison with `null`, or with a value that can't be null, a `let` local or a parameter has the proved type in the branches of `if`, `when` and the ternary and in the right operand of `&&` and `||`: `if s != null { Print(s.Length) }`, `v is Int ? v + 1 : 0`. It is then read as that type everywhere, without a box. The type also holds after `if s == null { return }`, and after any other branch that the paths on which the test fails leave with `return`, `break`, `continue` or a loop that never ends, and in everything that runs after `x!!`, `x as T` or `x ?? return`, such as `x.Length` in `x!!.Length + x.Length`. Where paths meet, each of them has to prove it: after a loop, its condition where it is false, and each `break`. `self` and stored `let` properties of the program are smart-cast in the same way, reached through such a value: `if person.Home.City != null { Print(person.Home.City.Length) }`. Tests add up: after `s is Shape && s is Named` the members of both types are usable, and where both have one, that of the type tested last is used. `a is Dog ? a : Cat()` is an `Animal` if `a` is declared as one. A `var`, and a property that is computed, `open`, `abstract`, `override` or from .NET, never is, and neither is one of a struct in an interface or `Any` value that a `mutating` implementation of an interface member can replace. Where that is why a use after a test is an error, a note at the test says so.
  - A `when` can test a value that may be null: `when name { null -> 0; "a", "b" -> 1; else -> name.Length }`. After `null ->`, or another condition that null fits, the subject is not null, also if it is a call, so `in 1...5 ->` can follow. `true`, `false` and `null` cover a `Bool?` without `else`. Each entry knows that the conditions before it were false.
  - `null`, `??`, `?.`, `!!` and smart casts work in default values, which can use the parameters before them: `func F(a: String? = null, n: Int = a?.Length ?? 0)`, `= a != null ? a.Length : 0`. C# callers can leave out a parameter whose default is `null`, or a literal for a nullable primitive type, as in `n: Int? = 5`.
  - A variable that is assigned only in code that may be skipped, such as the right side of `??` or an argument after `?.`, does not count as assigned afterwards, except where a condition, `!!` or a jump after `??` rules out that it was skipped: `if s != null && Int.TryParse(s, &n) { Print(n) }`.
  - `[AllowNull]`, `[DisallowNull]`, `[MaybeNull]` and `[NotNull]` on .NET members count, so a property can take null and never give it: `Console.Out.NewLine = null; Print(Console.Out.NewLine.Length)`. `x.ToString()` is a `String` on every value, and throws `NullReferenceException` if an override returns null.
  - A call of a .NET method with `[NotNullWhen]`, `[MaybeNullWhen]` or `[NotNull]` on a parameter is a test of its argument: `s` is a `String` after `if String.IsNullOrEmpty(s) { return }` and after `ArgumentNullException.ThrowIfNull(s)`, and with `let v: Version?`, `v` is a `Version` in `if Version.TryParse(text, &v) { ... }`.
  - Overloads that differ only in the `?` of a reference type are an error.
  - C# callers see every `?`, and that a type without one is never null, in functions, constructors, properties and generated members. So does a program that uses a Silk library: it calls, overrides and implements the members of the library with the types that they were declared with.
  - `?.`, `?[`, `??` and `!!` on a value that is never null, and a comparison of it with `null`, are a warning each, also after a smart cast. They keep their meaning: `name?.Length` is an `Int?`.
  - An override or implementation can return a `String` for a `String?`, and one member can implement an `F(): Any` and an `F(): String?`. Its parameters keep their `?`, and `Int` and `Int?` stay different types.
- **Diagnostics:** report real `line:col` positions. Anything else is rejected with a "not yet supported" error instead of producing a broken assembly.
- **Next:** V9 (error handling). Bitwise operators were deferred out of V1; ranges become values with the standard library (V14).

## Architecture

```
.silk source
  → Lexer      (src/Silk.Compiler/Lexer)       tokens, string interpolation, soft terminators
  → Parser     (src/Silk.Compiler/Syntax)      recursive descent + Pratt expressions, error recovery
  → Binder     (src/Silk.Compiler/Binding)     name resolution, type checking → bound tree
  → Lowerer    (src/Silk.Compiler/Lowering)    rewrites when, for over ranges, range tests, string templates and String + value chains (into one flat concatenation with explicit text conversions), calls of the intrinsics (Print and the numeric conversion members), out-of-order named arguments, receivers and read-only references that need a temporary, and function ends into the lowered node set
  → Flow       (src/Silk.Compiler/Analysis)    reachability, definite assignment, single assignment of let and too early reads of top-level properties, on the lowered tree
  → Emitter    (src/Silk.Compiler/Emit)        first keeps the object of a smart-cast value where it is converted or a member runs on it (SmartCastObjects, in Lowering), then evaluates values that branch before it pushes an address, and a `try` before it pushes anything (BranchHoister, in Lowering), then IL via System.Reflection.Metadata → in-memory PE image
  → Output     (src/Silk.Compiler)             IAssemblyOutput: DiskAssemblyOutput writes .dll + runtimeconfig (CLI), InMemoryAssemblyOutput keeps the image (tests)
```

| Aspect | Choice |
|--------|--------|
| Host language | C# 14 on .NET 10 |
| IL emission | `System.Reflection.Metadata` (no external dependencies) |
| Tests | xUnit: per-phase unit tests plus end-to-end tests that execute the output |
| Language target | .NET 10 minimum for applications; .NET Standard 2.1 for libraries |
