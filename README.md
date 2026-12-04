# A Gnome Story

![A Gnome Story cover showing two gnomes on a city street](docs/img/cover-city.png)

**One gnome steers. The other works the pedals. Good luck agreeing on when to brake.**

*A Gnome Story* is an **online co-op road trip for 8 players in four teams of two**. Each pair shares a car and talks its way from the city to the beach.

## The road trip

- **Share the controls.** One player steers while another works the accelerator and brake. Use built-in voice chat to get through the next corner together.
- **Drive a different route each time.** The seed changes the length, bends, scenery and roadside encounters between the city and the beach. Look for vehicle upgrades in roadside camps.
- **Clear the route together.** Cross ravines and crumbling rope bridges at full speed, weave through quarries and sheep pens, bounce over fallen giants on mushroom caps, and head out on foot to release logging chains, power a relay and operate a winch, or split up to light three lanterns hidden in the woods. Campfires save a checkpoint for your team. The trip is designed for roughly 10–20 minutes, depending on the seed and the crew.
- **Pick your path.** Forks offer a safe detour or a risky shortcut. Side trails lead to treasure, floating islands, viewpoints, or nowhere at all.

| Split the driving | Clear the road | Cross the snowy pass |
| :---: | :---: | :---: |
| ![Two gnomes sharing the controls of a red car beside cornfields](docs/img/co-op-driving.png) | ![Two gnomes moving a fallen log off a forest road](docs/img/forest-roadblock.png) | ![A red car with two gnomes driving along a snowy mountain pass](docs/img/snowy-mountain-pass.png) |

<details>
<summary>Alternate cover artwork</summary>

![A Gnome Story cover showing the gnomes and their car at the beach](docs/img/cover-beach.png)

</details>

## Play online

Choose **Join** for matchmaking or create a lobby to play with friends. The host can start once all eight places are filled. Enter an integer in **World seed** to replay a route or leave the field blank for a random seed. In game, **Pause → Copy seed** copies the current seed.

Approach the car marked with your team number and use **Interact** to pick **Steering** or **Pedals**. Set up your microphone and choose voice detection or push-to-talk under **Settings → Audio**.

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
4. To preview a route locally, open [ProceduralJourney](Assets/Scenes/ProceduralJourney.unity) and press **Play**. Set **Preview Seed** on the PurrNet object to try a specific route.

[GameScene](Assets/Scenes/GameScene.unity) contains the original handcrafted route for level editing.

## Project guide

| What you’re looking for | Where to go |
| --- | --- |
| Procedural route and decorative assets | [ProceduralJourney](Assets/Scenes/ProceduralJourney.unity) |
| Terrain, roads, fields and vegetation tools | [Low Poly World guide](Assets/Packages/LowPolyWorld/README.md) |
| Voice chat, audio, HUD, recovery and vehicle systems | [Technical notes](docs/technical-notes.md) |
| Edit Mode tests | [Assets/Tests/Editor](Assets/Tests/Editor) |
