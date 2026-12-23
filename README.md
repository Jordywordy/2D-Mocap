# 2D Mocap

## Install it
Download **Install/2D Mocap 1.0.unitypackage** from this page, open your Unity 6 project, then double-click the file and press **Import**.
To build that file from this repository: `python3 tools/pack.py "2D Mocap.unitypackage"`. Checks: `tools/compile.sh`.

## What it does

Puts real recorded movement (mocap) on your own 2D drawing. You paint the character once, in parts, and every movement works on it.
Open it with **Tools > 2D Mocap > Open 2D Mocap**. The four steps are on the left. A green tick means that a step is done.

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
- **Do it for me** finds the best piece, turns the body side-on, makes it repeat if it should, and stops the feet from sliding.
- Not quite right? Choose **What is it?** (walk, run, jump, attack...) and the settings change to suit it.
- Drag the white ends in the bar at the bottom to use another piece.
- On the left you see the mocap, on the right your character. Orange is near, blue is far. The lines on the ground pass at the speed your hero should move, so you would see a foot slide.

**Keys:** space = play or pause, left and right arrow = one frame, Home and End = beginning and end, Cmd+Z (Ctrl+Z on Windows) = undo.

## The right walking speed
Under step 3 you see how fast the hero should move for the feet to match the ground. Type your hero's real speed and press **Match it**, and the animation changes its speed to fit. In the Metroidvania Toolkit that number is *Max Run Speed* in the hero's Movement Profile.

## Into your game
- **Make the character with this movement** makes a prefab and an animation. Press it again after a change and both are updated. Things you added to the prefab stay, but changes you made by hand in the Animation window are replaced.
- **Add all movements** makes an animation of every movement in your list.
- **Save as pictures** makes a PNG of every frame and an animation that shows them. Use this for the Frame Data tool and for the toolkit's Animation Setup, which work with pictures.

## Good to know
- Your work is in **Assets/My 2D Mocap**. The tool is in **Assets/2D Mocap**. Installing a newer version only changes the tool.
- Your mocap files and your painting are never changed. The tool works on copies.
- Nothing of the tool runs in your finished game. The game only has ordinary sprites and animations.
- A movement where the actor turns to face the viewer looks flatter on a drawing. Side-on movements look best.
- Fingers and faces don't move. The hand is one part.
- To remove the tool, delete the *2D Mocap* folder. Characters, animations and pictures you made keep working.
