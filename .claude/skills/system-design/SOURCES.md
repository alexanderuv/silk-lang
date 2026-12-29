# Sources

| Principle | Source |
|---|---|
| Single responsibility | [Martin](https://blog.cleancoder.com/uncle-bob/2014/05/08/SingleReponsibilityPrinciple.html) |
| Common closure, acyclic and stable dependencies, dependency inversion, interface segregation | [Martin's principles](https://learn.microsoft.com/en-us/archive/blogs/rido/principlesofobjectorienteddesign) |
| Liskov substitution | [Martin, 1996](https://cs.utexas.edu/~downing/papers/LSP-1996.pdf) |
| Cohesion and coupling | [Constantine and others](https://en.wikipedia.org/wiki/Cohesion_(computer_science)), [Microsoft](https://learn.microsoft.com/en-us/archive/msdn-magazine/2008/october/patterns-in-practice-cohesion-and-coupling) |
| Information expert, protected variations | [Larman's GRASP](https://en.wikipedia.org/wiki/GRASP_(object-oriented_design)) |
| Information hiding | [Parnas, 1972](https://www.cse.sc.edu/~mgv/csce590f20/ParnasCriteria.pdf) |
| Deep modules, different layer, different abstraction | [Ousterhout](https://web.stanford.edu/~ouster/cgi-bin/cs190-winter18/lecture.php?topic=modularDesign) |
| Explicit dependencies, separation of concerns | [Microsoft](https://learn.microsoft.com/dotnet/architecture/modern-web-apps-azure/architectural-principles) |
| Law of Demeter; tell, don't ask; command-query separation | [Hunt and Thomas](https://toolshed.com/articles/1998-07-01-TellDontAsk.html) |
| Connascence | [Page-Jones, summarized](https://dev.to/trikitrok/about-connascence-17ko) |
| Temporal coupling | [Seemann](https://blog.ploeh.dk/2011/05/24/DesignSmellTemporalCoupling/) |
| Temporary field | [Seemann](https://blog.ploeh.dk/2015/09/18/temporary-field-code-smell/) |
| Illegal states can't be represented | [Wayne](https://buttondown.com/hillelwayne/archive/making-illegal-states-unrepresentable/) |
| Parse, don't validate | [King](https://gwern.net/doc/www/lexi-lambda.github.io/e953c78476ecb5508b0dc82eec19394e843ae1cb.html) |
| Beck's four rules | [Fowler](https://martinfowler.com/bliki/BeckDesignRules.html) |
| Don't repeat yourself | [Hunt and Thomas, summarized](https://en.wikipedia.org/wiki/Don%27t_repeat_yourself) |
| The wrong abstraction | [Metz](https://sandimetz.com/blog/2016/1/20/the-wrong-abstraction) |
| Smells | [Fowler](https://www.informit.com/articles/article.aspx?p=2952392) |
| Test features, not code | [Kladov](https://matklad.github.io/2021/05/31/how-to-test.html) |
| Tests that guard the design | [Fitness functions](https://www.infoq.com/articles/fitness-functions-architecture/) |
| Complex and often changed code first | [Tornhill](https://www.infoq.com/news/2017/04/tornhill-prioritise-tech-debt) |
| Splitting a class that does too much | [Fowler's site](https://www.martinfowler.com/articles/class-too-large.html), [Demeyer and others](https://eng.libretexts.org/Bookshelves/Computer_Science/Programming_and_Computation_Fundamentals/Book%3A_Object-Oriented_Reengineering_Patterns_(Demeyer_Ducasse_and_Nierstrasz)/09%3A_Redistribute_Responsibilities/9.04%3A_Split_Up_God_Class) |
| Resolving apart from checking | [Kotlin](https://github.com/JetBrains/kotlin/blob/master/docs/fir/fir-basics.md) |
| Errors that follow from errors | [Rust](https://rustc-dev-guide.rust-lang.org/diagnostics/error-guaranteed.html), [Roslyn](https://github.com/dotnet/roslyn/blob/main/src/Compilers/CSharp/Portable/BoundTree/BoundNode.cs) |
| Immutable results between phases | [Swift](https://github.com/swiftlang/swift/blob/main/docs/RequestEvaluator.md), [Roslyn](https://github.com/dotnet/roslyn/blob/main/docs/wiki/Roslyn-Overview.md) |

Composition over inheritance comes from *Design Patterns* by Gamma, Helm, Johnson and Vlissides.
