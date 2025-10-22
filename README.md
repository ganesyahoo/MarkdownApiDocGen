# MarkdownApiDocGen

MarkdownApiDocGen is a .NET console application that generates Markdown API documentation for other .NET projects. It analyzes assemblies or source code and outputs structured Markdown files describing the public API.

## Features
- Analyze .NET assemblies or source code
- Generate Markdown documentation for classes, methods, properties, etc.
- Easy to use from the command line

## Getting Started
1. Build the project:
   ```sh
   dotnet build
   ```
2. Run the tool with the path to a .NET assembly or project:
   ```sh
   dotnet run -- <path-to-assembly-or-project>
   ```

## Roadmap
- Support for XML doc comments
- Customizable templates
- Output to a specified directory

## License
MIT
