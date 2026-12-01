# A Gnome Story

![A Gnome Story cover showing two gnomes on a city street](docs/img/cover-city.png)

**One gnome steers. The other works the pedals. Good luck agreeing on when to brake.**

*A Gnome Story* is an **online co-op road trip for at least 2 players**. Share one car and talk your way from the city to the beach at the end of the world.

## The road trip

- **Share the controls.** One player steers while another works the accelerator and brake. Use built-in voice chat to get through the next corner together.
- **Take the scenic route.** Drive through cornfields, forests and snowy passes. Look for engines, brakes and tires in farmyards and roadside camps.
- **Get out when the road gets rough.** Drag fallen logs out of the way, stop at campfires to unlock shared checkpoints, and watch out for sheep.

| Split the driving | Clear the road | Cross the snowy pass |
| :---: | :---: | :---: |
| ![Two gnomes sharing the controls of a red car beside cornfields](docs/img/co-op-driving.png) | ![Two gnomes moving a fallen log off a forest road](docs/img/forest-roadblock.png) | ![A red car with two gnomes driving along a snowy mountain pass](docs/img/snowy-mountain-pass.png) |

<details>
<summary>Alternate cover artwork</summary>

![A Gnome Story cover showing the gnomes and their car at the beach](docs/img/cover-beach.png)

</details>

## Play online

Choose **Join** for automatic matchmaking or create a lobby to play with friends. Once in the game, approach the car and use **Interact** to pick **Steering** or **Pedals**. Set up your microphone and choose voice detection or push-to-talk under **Settings → Audio**.

### Default keyboard controls

| On foot and in menus | Vehicle and voice |
| --- | --- |
| **WASD / Arrow keys** — Move | **A / D** or **← / →** — Steer |
| **Mouse** — Look around | **W / S** or **↑ / ↓** — Accelerate / brake |
| **Left Shift** — Sprint | **H** — Horn |
| **Space** — Jump / exit the car | **L** — Headlights |
| **E** — Interact (hold for the action wheel) | **T** — Hold to talk in push-to-talk mode |
| **V** — Switch camera view | |

## Open the Unity project

1. Install **Unity 6000.6.8f1** through Unity Hub. The required version is recorded in [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt).
2. Clone this repository and run `git lfs pull` from the project folder to fetch the source art stored with Git LFS.
3. Add the project folder in Unity Hub, wait for the import, then open [MenuScene](Assets/Scenes/MenuScene.unity) and press **Play**.
4. To try the shared driving controls locally, run the game in the editor and a second desktop build, then join the same lobby from both.

[GameScene](Assets/Scenes/GameScene.unity) contains the playable world and is the scene to open for level editing.

## Project guide

| What you’re looking for | Where to go |
| --- | --- |
| Points of interest, checkpoints and road layout | [GameScene](Assets/Scenes/GameScene.unity) |
| Terrain, roads, fields and vegetation tools | [Low Poly World guide](Assets/Packages/LowPolyWorld/README.md) |
| Voice chat, audio, HUD, recovery and vehicle systems | [Technical notes](docs/technical-notes.md) |
| Edit Mode tests | [Assets/Tests/Editor](Assets/Tests/Editor) |
