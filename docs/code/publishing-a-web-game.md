# Publishing a Web Game

## Introduction

This page covers putting a KNI or MonoGame web game online once it runs on your computer. If your game has no Gum project, start at step 4.

## Publishing

These steps assume your Gum project is in `wwwroot/Content/GumProject`, as set up in [Loading a Gum Project](getting-started/setup/loading-a-gum-project-.gumx.md).

1. Pack your Gum project into one file, so the browser downloads one file instead of many. [Install gumcli](../cli/README.md), then run this in your web project's folder before every publish:

    ```
    gumcli pack wwwroot/Content/GumProject/GumProject.gumj -o wwwroot/Content/GumProject.gumpkg
    ```

    [pack](../cli/pack.md#leaving-out-unused-elements) can also leave out elements your game does not use.
2. In Release builds, pass `"GumProject.gumpkg"` to `GumUI.Initialize` in place of `"GumProject/GumProject.gumj"`.
3. Add this to your web project's `.csproj` so the loose files are not published too:

    ```xml
    <ItemGroup Condition="'$(Configuration)' == 'Release'">
      <Content Remove="wwwroot\Content\GumProject\**" />
    </ItemGroup>
    ```
4. Publish to a folder outside your project:

    ```
    dotnet publish -c Release -o <publish folder>
    ```
5. Upload the contents of `<publish folder>/wwwroot`.

{% hint style="warning" %}
Do not upload the output of `dotnet build`, even a Release build. It ran 3 to 4 times slower than a published build when measured in a KNI game.
{% endhint %}

## Checking Compression

Players download the full-size files unless your web host sends compressed ones. To check, open the uploaded game with your browser's network tools showing. The files in `_framework` ending in `.wasm` should have a `content-encoding` response header of `br` or `gzip`.

If your host cannot do this, a game made from the KNI template can decompress the files itself. Set `enableBrotliDecompression` to `true` in `wwwroot/index.html`. The setting does nothing on `localhost`. On your host, the downloaded file names then end in `.br`.

## Add-ons That Make the Download Larger

These sizes are from the KNI sample:

| Add-on | Added download | When |
|---|---|---|
| `Gum.KNI.ShadowDusk` or `Gum.MonoGame.ShadowDusk` | 23.7 MB uncompressed | The game loads its first shader file, such as a `.fx` |
| `Gum.Expressions` | 2.6 MB compressed | Every game that references the package |
