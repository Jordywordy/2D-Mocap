# 2D Mocap

## Install it
Download **Install/2D Mocap 1.4.unitypackage** from this page, open your Unity 6 project, then double-click the file and press **Import**.
To build that file from this repository: `python3 tools/pack.py "2D Mocap.unitypackage"`. Checks: `tools/compile.sh`.

## What it does

Puts real recorded movement (mocap) on your own 2D drawing. You paint the character once, in parts, and every movement works on it.
Open it with **Tools > 2D Mocap > Open 2D Mocap**. The steps are on the left. A green tick means that a step is done.

## Try it first (one minute)
1. Press **Walk** under Samples. The practice puppet starts to walk.
2. Try **Run**, **Idle**, **Slash** and **Jump**.
3. Press **Make the character with this movement**, then **Show it in the scene**, then Unity's **Play** button.

## Use your own drawing
1. Press **Save the template...** and open the picture in Procreate, Photoshop, Krita or any program with layers.
2. Paint each part over its pale shape, on a new layer. The character faces right. Stay inside the frames.
3. Paint a little past the circles. A knee or elbow then never shows a gap when it bends.
4. Hide the template layer and save as **PNG** with a see-through background. Save the whole picture, don't crop it.
5. Drop the PNG into the window. The parts are cut out and connected by themselves.

- **Near** is the arm and leg you see in front, **far** the ones behind the body. If you leave the far ones empty, the near ones are used, a little darker. So you only have to paint 9 parts.
- **Check my drawing** says what could go wrong, such as a gap or a part that's cut off.
- **Move the joints** is for characters with other proportions. Drag a circle to where that part turns. Drag the green circle on a foot to the toes, right above the ground.
- **A new version of your painting?** Save it under the same name and drop it in again. Joints and movements stay.

## Start with a pencil sketch
Print the template, draw on it, and take a photo with all four corner crosses in it. Or draw on the template in any program without hiding it.
Drop the photo into the window, drag the four circles onto the crosses, and press **Straighten and clean it**. Draw closed lines: inside them the paper stays, outside it goes.

## Use real mocap
- Drop an **FBX** or **BVH** file into the window. Mixamo (free, needs an Adobe account) works well: choose *FBX for Unity*. Check the licence of files from other places.
- **A whole folder...** reads every FBX and BVH file in a folder at once. You can also drop the folder into the window. Files that can't be used are listed at the end, and the others still work.
- **Do it for me** finds the best piece, turns the body side-on, makes it repeat if it should, and stops the feet from sliding.
- Not quite right? Choose **What is it?** (walk, run, jump, attack...) and the settings change to suit it.
- Drag the white ends in the bar at the bottom to use another piece.
- On the left you see the mocap, on the right your character. Orange is near, blue is far. The lines on the ground pass at the speed your hero should move, so you would see a foot slide.

**Keys:** space = play or pause, left and right arrow = one frame, Home and End = beginning and end, Cmd+Z (Ctrl+Z on Windows) = undo.

## Use Blender
Blender is a free 3D program. Make a move there once and send it here with one button, as finished pictures, as movement for your own drawing, or as pages to paint over. You need Blender 4.2 or newer.

**Get ready (once)**
1. In Unity, choose **Tools > 2D Mocap > From Blender** and press **Save the add-on and the starter file...**.
2. Open Blender and drag *2D Mocap for Blender.zip* into its window. Press **OK**.
3. Open *2D Mocap starter.blend*. You see a figure of 1.8 meters, with a line on the wall for every meter. Press the space bar: it runs.
4. In Unity, press **Copy my project's folder**. In Blender, press **N** in the 3D view, open the page **2D Mocap** and paste it into **Project**. With the Metroidvania Toolkit 0.24.2 or newer, the height and the pixels come from *My Sizes*.

**Send moves**
1. Under **2. Moves**, tick what you want to send. The play button shows a move. The round arrows are for moves that repeat.
2. Under **3. To Unity**, choose **Pictures**, **Movement** or both, and press **Send to Unity**. Escape stops it.
3. Go back to Unity. Every move is an animation now, and the character is a prefab with all of them. Send again after a change, and everything that uses them follows.

- **Painted** gives flat colours, one shadow tone and an ink line. **As in Blender** uses your own lights and materials.
- **Pictures a second:** 12 looks hand-drawn, 8 is quick to paint over, 24 is smooth.
- **Movement** puts the move in the list of the 2D Mocap window, where your own drawing can use it. Settings you made there stay when you send again.
- **Stay on the spot** is on for games: your hero's own movement carries the pictures, and jumps stay on the floor.
- A move that doesn't travel in Blender has no speed for **Match it**. Set its speed by eye, or let the character really walk forward in Blender.

**Bring your own character**
1. Click it in Blender and press **Make my character fit**. It gets the right height, with its feet on the floor.
2. Press **Show it from the side**. If it looks the wrong way, change **Looks**. **Towards the viewer** shows a little of the face.

Your character itself isn't changed: it hangs on a circle named after it. Every move of its skeleton is in the list.

**Paint over the movement**
1. In Blender, open **Draw over it** and press **Make pages to draw over**. You get a pale picture for every moment, with a line for the floor.
2. Paint each page on a new layer, hide the pale layer and save it as PNG with the same name and size.
3. In Unity, press **Bring in my painted pages...** and choose the folder. A few pages at a time is fine: the picture before stays longer until the next one is painted.

Painted pages become a character of their own, so sending from Blender again never replaces them.

## Make an attack feel good
Under step 3, when **What is it?** is Attack:
- The orange piece in the bar at the bottom is the moment that hurts. Drag its ends, or press **Find the hit**.
- Tick **My own timing** to set the wind-up, the hit and the recovery in frames (60 a second), or press **Light**, **Normal**, **Heavy** or **Boss**.
- **Snappier** holds the poses longer and moves faster between them. **Squash and stretch** is for jumps and leaps.

## Fix a pose
1. Open **Fix a pose, and saved poses** under step 3 and go to a frame with the arrow keys.
2. Drag the circles. Pull a hand or foot and the elbow or knee bends along. The circle in the middle moves the whole body.
3. **Blend** says how long before and after it can be felt. **Change the whole movement like this** holds the sword arm higher all the time, for example.

White dots in the bar at the bottom are your changes. **Use it** puts a ready pose on the frame, such as *Wind-up* or *Strike*, and **Save this pose** keeps your own. The ghosts show the poses before and after.

## Join two movements
Open **Join with another movement**, choose what comes next, and press **Join them**. The tool looks for the moment where they fit best. The result is a new movement, for example *Run then Slash attack*.

## Weapon, cape, hair and outfits
Open **Weapon, cape, hair and outfits** under step 1.
- Try **Practice sword** and **Practice cape**. For your own, choose **Add my own picture...** with a PNG of only that thing. Paint a sword pointing up and a cape hanging down.
- Click its picture where the hand holds it, and drag the white circle in the view to put it in the right place.
- With the Metroidvania Toolkit 0.23.0 or newer, **A weapon from the Weapon Studio** puts one of your game's weapons in the hand, at its own size. Connect your hero in step 5 again afterwards. In the game the hand then shows whichever weapon the player has equipped. The swoosh keeps the length of the weapon you chose here.
- **Swings by itself** is for capes, scarves and hair. It keeps swinging in the game, also when your hero turns or stops.
- **Swoosh while hitting** paints a trail behind the blade.
- **Add an outfit...** takes the same template with only the parts that change painted on it, such as a helmet and armour.

## Colour variants
Under step 1, open **Weapon, cape, hair and outfits**, then **Make a colour variant**.
1. Press **Fire**, **Ice**, **Poison**, **Shadow** or **Gold**, or move the sliders. The character shows it at once.
2. Tick **Change only one colour** to change the cloak and leave the skin alone. Use the pipette to pick that colour from the character. Colours close to it, such as brown next to red, may change a little too: lower **And colours like it** if they do.
3. Give it a name and press **Keep it as an outfit**. Your painting isn't changed.

## Attitude: the same walk, another character
Under step 1, choose **Attitude**: *Heavy brute*, *Sneaky*, *Tired* or *Proud*. It belongs to the character, so one walk looks different on every enemy without new mocap. **How much** makes it weaker or stronger, and **Make my own attitude** has a slider for everything. The feet still hold on to the ground. If you change it later, press **Add all movements** to bring the animations up to date.

## The right walking speed
Under step 3 you see how fast the hero should move for the feet to match the ground. Type your hero's real speed and press **Match it**, and the animation changes its speed to fit. In the Metroidvania Toolkit that number is *Max Run Speed* in the hero's Movement Profile.

## Into your game
- **Make the character with this movement** makes a prefab and an animation. Press it again after a change and both are updated. Things you added to the prefab stay, but changes you made by hand in the Animation window are replaced.
- **Add all movements** makes an animation of every movement in your list.
- **Save as pictures** makes a PNG of every frame and an animation that shows them. Use this for the Frame Data tool and for the toolkit's Animation Setup, which work with pictures.

- For an attack, with the Frame Data tool in your project: **Also make a Frame Data attack** puts hit boxes on the weapon by itself. Boxes you change later are kept when you save the pictures again.

- **All characters** (from two characters on): **Get this movement** gives the movement you see to every character, **Get all of them** gives them everything.
- **Save all movements as pictures** does the same as *Save as pictures* for your whole list.

## Try it in the practice room
Press **Try it in the practice room** under step 4. Unity starts to play a small room with your character. Move with A and D or the arrow keys, hold Shift to run, press Space to jump, and use the numbers for your other moves. The posts count your hits, but only when the hand, foot or blade really reaches them while the attack hurts. You can slow it down to 50% or 25%.
Press Unity's Play button to stop. Your own scene is back as it was.

## Into the Metroidvania Toolkit
Step 5 is there when the toolkit (0.21.0 or newer) is in your project.
1. Click your hero or an enemy in the scene and press **The selected one**. For every enemy of a kind, drag its prefab from the Project window to **Who gets it?** instead.
2. The list shows which motions it has and which are missing. The important ones come first. Change the choice next to a motion if another movement fits better. **Find** opens Mixamo and copies words to search for.
3. A jump has three moments in it. Press **Take ... apart into up, falling and landing** to use all three.
4. Press **Put (your character) on (your hero)**, save the scene and press Play.

- A missing motion is no problem: the list says what is shown instead.
- **Attacks last exactly as long as in the toolkit** gives the wind-up, the hit and the recovery the numbers of the attack or enemy profile. Changed those numbers? Press the button again.
- **Feet match its real speed** does the same for walking and running. It says so when the speed is too far off to match.
- **As tall as its body** makes the character as big as what gets hit.
- The character wears the outfit you chose in step 1, so one painting can be a normal enemy, a fire one and an elite.
- When the toolkit makes the hero or enemy flash, fade, turn round or hide, the character does the same. The old picture stays on the object, but isn't shown.
- Attacks without an Animator trigger get one in their enemy or boss profile. Nothing else in your profiles is changed.
- Cmd+Z (Ctrl+Z on Windows) takes it off again in a scene. A prefab is changed in its file, so make a copy first if you want to keep the old one.

## Sounds, dust and hits
Every character has the component **Mocap Character** with three events: *Footstep*, *Hit Starts* and *Hit Ends*. Press **+** under one and choose what should happen, such as playing a sound. In your own scripts, `MocapCharacter.Wear("Armour")` changes the outfit.

## Good to know
- Your work is in **Assets/My 2D Mocap**. The tool is in **Assets/2D Mocap**. Installing a newer version only changes the tool.
- Your mocap files and your painting are never changed. The tool works on copies.
- In your finished game only small things run: swinging parts, the swoosh, footsteps and outfits. **Tools > 2D Mocap > Switches** has Included, On, Player and Dev for each. Everything else is ordinary sprites and animations.
- A movement where the actor turns to face the viewer looks flatter on a drawing. Side-on movements look best.
- Fingers and faces don't move. The hand is one part.
- To remove the tool, delete the *2D Mocap* folder. Animations and pictures you made keep working, but capes, swooshes and outfits stop, because they need the tool's scripts.
