# FlatRedBall 2

## Introduction

FlatRedBall 2 (FRB2) is a 2D game engine built on MonoGame. FRB2 games reference Gum and initialize it for you, so a new FRB2 game can show Gum UI right away.

## Creating a New Project

FRB2 requires the .NET 10 SDK. For prerequisites and troubleshooting, see the FRB2 [Setup page](https://docs.flatredball.com/flatredball2/setup).

1.  Install the FRB2 project templates:

    ```bash
    dotnet new install FlatRedBall2.Templates
    ```
2.  Create a game. `frb2-desktop` creates a desktop game, and `frb2-multiplatform` creates a game with both desktop and web projects:

    ```bash
    dotnet new frb2-desktop -n MyGame
    ```
3.  Run the desktop project:

    ```bash
    dotnet run --project MyGame/MyGame.Desktop
    ```

The window shows the text "Hello from FlatRedBall 2". This text is a Gum `Label`, created in `MyGame.Common/Screens/GameScreen.cs`.

Next, you can add a Gum project to your game. For more information see the [Adding/Initializing Gum](../adding-initializing-gum/flatredball2.md) page.
