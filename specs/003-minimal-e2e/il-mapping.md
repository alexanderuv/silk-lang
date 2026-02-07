# IL Mapping: Minimal End-to-End Compiler

**Date**: 2026-02-07
**Feature**: 003-minimal-e2e
**Scope**: IL emission for M3 supported constructs

---

## Overview

This document defines the IL (Intermediate Language) emission patterns for constructs supported in Milestone 3. Each Silk construct is mapped to its corresponding .NET IL sequence.

---

## 1. Literals

### String Literals

**Silk:**
```silk
"Hello, World!"
```

**IL:**
```il
ldstr "Hello, World!"
```

**Stack Effect:** +1 (pushes string reference)

### Integer Literals

**Silk:**
```silk
42
```

**IL (small values -1 to 8):**
```il
ldc.i4.s 42    // Short form for -128 to 127
```

**IL (larger values):**
```il
ldc.i4 12345  // Full 32-bit constant
```

**Optimized forms:**
| Value | Opcode |
|-------|--------|
| -1 | `ldc.i4.m1` |
| 0 | `ldc.i4.0` |
| 1 | `ldc.i4.1` |
| 2 | `ldc.i4.2` |
| 3 | `ldc.i4.3` |
| 4 | `ldc.i4.4` |
| 5 | `ldc.i4.5` |
| 6 | `ldc.i4.6` |
| 7 | `ldc.i4.7` |
| 8 | `ldc.i4.8` |

**Stack Effect:** +1 (pushes int32)

---

## 2. Variables

### Variable Declaration with Initialization

**Silk:**
```silk
let message = "Hello"
```

**IL:**
```il
.locals init (
    string V_0
)

ldstr "Hello"
stloc.0
```

**Process:**
1. Declare local in method signature with type
2. Evaluate initializer expression
3. Store to local slot

### Variable Reference

**Silk:**
```silk
Print(message)
```

**IL:**
```il
ldloc.0
call void [System.Console]System.Console::WriteLine(string)
```

**Optimized forms for load:**
| Slot | Opcode |
|------|--------|
| 0 | `ldloc.0` |
| 1 | `ldloc.1` |
| 2 | `ldloc.2` |
| 3 | `ldloc.3` |
| 4+ | `ldloc.s <index>` or `ldloc <index>` |

**Optimized forms for store:**
| Slot | Opcode |
|------|--------|
| 0 | `stloc.0` |
| 1 | `stloc.1` |
| 2 | `stloc.2` |
| 3 | `stloc.3` |
| 4+ | `stloc.s <index>` or `stloc <index>` |

---

## 3. Function Declarations

### Basic Function

**Silk:**
```silk
func Greet() {
    Print("Hi")
}
```

**IL:**
```il
.method public static void Greet() cil managed
{
    .maxstack 1

    ldstr "Hi"
    call void [System.Console]System.Console::WriteLine(string)
    ret
}
```

### Function with Parameters

**Silk:**
```silk
func Greet(name: String) {
    Print(name)
}
```

**IL:**
```il
.method public static void Greet(string name) cil managed
{
    .maxstack 1

    ldarg.0         // Load first parameter
    call void [System.Console]System.Console::WriteLine(string)
    ret
}
```

**Parameter access:**
| Param | Opcode |
|-------|--------|
| 0 | `ldarg.0` |
| 1 | `ldarg.1` |
| 2 | `ldarg.2` |
| 3 | `ldarg.3` |
| 4+ | `ldarg.s <index>` or `ldarg <index>` |

### Entry Point (Main)

**Silk:**
```silk
func Main() {
    Print("Hello, World!")
}
```

**IL:**
```il
.method public static void Main() cil managed
{
    .entrypoint     // Marks as assembly entry point
    .maxstack 1

    ldstr "Hello, World!"
    call void [System.Console]System.Console::WriteLine(string)
    ret
}
```

---

## 4. Function Calls

### Built-in Function (Print)

**Silk:**
```silk
Print("Hello")
Print(42)
```

**IL (string overload):**
```il
ldstr "Hello"
call void [System.Console]System.Console::WriteLine(string)
```

**IL (int overload):**
```il
ldc.i4.s 42
call void [System.Console]System.Console::WriteLine(int32)
```

### User-Defined Function Call

**Silk:**
```silk
func Greet() { Print("Hi") }
func Main() { Greet() }
```

**IL:**
```il
.method public static void Main() cil managed
{
    .entrypoint
    .maxstack 0

    call void Program::Greet()
    ret
}
```

### Function Call with Arguments

**Silk:**
```silk
func Greet(name: String) { Print(name) }
func Main() { Greet("Developer") }
```

**IL:**
```il
.method public static void Main() cil managed
{
    .entrypoint
    .maxstack 1

    ldstr "Developer"      // Push argument
    call void Program::Greet(string)
    ret
}
```

---

## 5. Type Mappings

| Silk Type | .NET Type | IL Type Spec |
|-----------|-----------|--------------|
| Int | System.Int32 | `int32` |
| String | System.String | `string` |
| Unit | System.Void | `void` |

---

## 6. Assembly Structure

### Minimal Assembly

```il
// Assembly identity
.assembly hello
{
    .ver 1:0:0:0
}

// External references
.assembly extern System.Runtime
{
    .publickeytoken = (B0 3F 5F 7F 11 D5 0A 3A)
    .ver 10:0:0:0
}

.assembly extern System.Console
{
    .publickeytoken = (B0 3F 5F 7F 11 D5 0A 3A)
    .ver 10:0:0:0
}

// Module
.module hello.dll

// Type containing all functions
.class public auto ansi abstract sealed beforefieldinit Program
    extends [System.Runtime]System.Object
{
    // Methods go here
}
```

**Key points:**
- Assembly metadata includes name and version
- External assembly references for System.Runtime and System.Console
- All user functions placed in a static class named "Program"
- Class marked `abstract sealed` (static in C# terms)

---

## 7. Method Body Structure

### Components

```il
.method public static void Example() cil managed
{
    // 1. Max stack depth
    .maxstack 2

    // 2. Local variable declarations
    .locals init (
        string V_0,
        int32 V_1
    )

    // 3. IL instructions
    ldstr "Hello"
    stloc.0
    ldc.i4.1
    stloc.1
    ldloc.0
    call void [System.Console]System.Console::WriteLine(string)

    // 4. Return
    ret
}
```

### Max Stack Calculation

Track maximum stack depth during IL emission:

| Instruction | Stack Delta |
|-------------|-------------|
| `ldstr`, `ldc.i4` | +1 |
| `ldloc`, `ldarg` | +1 |
| `stloc`, `starg` | -1 |
| `call` (n args, void) | -n |
| `call` (n args, non-void) | -n+1 |
| `ret` | empties stack |

---

## 8. External Method References

### Console.WriteLine Overloads

**String overload:**
```il
call void [System.Console]System.Console::WriteLine(string)
```

**Int32 overload:**
```il
call void [System.Console]System.Console::WriteLine(int32)
```

**Object overload (fallback):**
```il
call void [System.Console]System.Console::WriteLine(object)
```

### Creating Method Reference

```csharp
// 1. Assembly reference
var systemConsoleRef = metadataBuilder.AddAssemblyReference(
    metadataBuilder.GetOrAddString("System.Console"),
    new Version(10, 0, 0, 0),
    default,
    metadataBuilder.GetOrAddBlob(publicKeyToken),
    AssemblyFlags.PublicKey,
    default);

// 2. Type reference
var consoleTypeRef = metadataBuilder.AddTypeReference(
    systemConsoleRef,
    metadataBuilder.GetOrAddString("System"),
    metadataBuilder.GetOrAddString("Console"));

// 3. Method signature
var writeLineSignature = new BlobBuilder();
new BlobEncoder(writeLineSignature)
    .MethodSignature()
    .Parameters(1,
        returnType => returnType.Void(),
        parameters => parameters.AddParameter().Type().String());

// 4. Member reference
var writeLineRef = metadataBuilder.AddMemberReference(
    consoleTypeRef,
    metadataBuilder.GetOrAddString("WriteLine"),
    metadataBuilder.GetOrAddBlob(writeLineSignature));
```

---

## 9. Complete Example

### Silk Source

```silk
func Greet(name: String) {
    Print(name)
}

func Main() {
    let msg = "Silk Developer"
    Greet(msg)
}
```

### Generated IL

```il
.assembly hello { .ver 1:0:0:0 }
.assembly extern System.Runtime { .ver 10:0:0:0 }
.assembly extern System.Console { .ver 10:0:0:0 }
.module hello.dll

.class public abstract sealed auto ansi beforefieldinit Program
    extends [System.Runtime]System.Object
{
    .method public static void Greet(string name) cil managed
    {
        .maxstack 1

        ldarg.0
        call void [System.Console]System.Console::WriteLine(string)
        ret
    }

    .method public static void Main() cil managed
    {
        .entrypoint
        .maxstack 1
        .locals init (
            string V_0
        )

        ldstr "Silk Developer"
        stloc.0
        ldloc.0
        call void Program::Greet(string)
        ret
    }
}
```

---

## 10. Error Cases

### Missing Entry Point

If no `Main` function is found:
- Emit assembly without `.entrypoint` directive
- Report error: "Entry point 'Main' function not found"
- Exit with code 1

### Undefined Identifier

Do not emit IL if binding errors exist. Report all errors first.

---

## Implementation Notes

1. **Token management**: All type/method references need metadata tokens assigned during emission
2. **String interning**: Use `metadataBuilder.GetOrAddString()` to avoid duplicate string entries
3. **Signature encoding**: Use `BlobEncoder` for method signatures
4. **Stack tracking**: Maintain running stack count to compute `.maxstack`
5. **Local indices**: Assign sequential indices to local variables during binding
