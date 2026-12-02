# HL7-V2

[![NuGet](https://img.shields.io/nuget/v/HL7-v2.svg)](https://www.nuget.org/packages/HL7-V2/)
![downloads](https://img.shields.io/nuget/dt/HL7-v2)
![github](https://img.shields.io/github/stars/Efferent-Health/HL7-v2?style=flat&color=yellow)
![build](https://github.com/Efferent-Health/HL7-v2/actions/workflows/main.yml/badge.svg?branch=main)
![Dependabot PRs](https://img.shields.io/github/issues-pr-raw/Efferent-Health/HL7-V2/dependabot?label=dependabot%20PRs)

This is a lightweight, high-performance library for composing and parsing HL7 2.x messages, for modern .NET applications. 

It is not tied to any particular version of HL7 nor validates against one. 

## Usage and compatibility

This library is distributed via [nuget](https://www.nuget.org/packages/HL7-v2/latest) and targets four frameworks:
- .NET Standard 2.0 for maximum compability, covering more than 40 .NET frameworks **(only version 3.x of the library)**
- .NET 8.0, 9.0 and 10.0 for better performance under the new Microsoft's cross-platform framework

For using the classes and methods mentioned below, declare de following namespace:

````cs
using Efferent.HL7.V2;
````

For performance reasons, version 4 won't support .NET Standard anymore.

## Documentation

Read the full documentation in the [wiki page](https://github.com/Efferent-Health/HL7-V2/wiki/Composing-a-new-HL7-message).

The wiki repo (separated) is automatically mirrored from the main repo's `/wiki` folder.

## Credits
This library superseeds a previous github project: https://github.com/Efferent-Health/HL7-dotnetcore (read [#1](https://github.com/Efferent-Health/HL7-V2/issues/1))

It has taken Jayant Singh's HL7 parser as its foundation: https://github.com/j4jayant/hl7-cSharp-parser

The field encoding and decoding methods have been based on: https://github.com/elomagic/hl7inspector
