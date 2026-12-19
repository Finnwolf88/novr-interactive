# Controller bindings

NOVR uses the connected **controllers**, not the headset brand, to select its default layout. Use PC SteamVR streaming with a tracked OpenXR session before starting the game. This does not run Nuclear Option directly on a standalone headset.

The virtual stick and throttle work across aircraft. Original instrument displays remain in place; added MFDs are removed. Added cockpit switches and panels are removed. All aircraft use the refined FS-20 stick and grip; helicopters pair it with the complete native utility-helicopter collective lever. Flight actions, including gear, radar and ejection, are also available in View.

## Default right-handed layout

Flight buttons require the assigned handle held or toggle-latched. Cycling happens on button release. Guns and countermeasures are held actions. Select target and Unselect are a tap or a hold, as in the game.

| Action | Steam Frame | Touch / Quest |
| --- | --- | --- |
| Guns | Right trigger | Right trigger |
| Selected missile / bomb release | A | A |
| Select target in the cue; hold for the group | Right thumbstick click | Right thumbstick click |
| Unselect latest target; hold to clear all | B | B |
| Next weapon | Y on stick hand | Y on throttle hand |
| Countermeasures | Left D-pad down | X |
| Wheel / air brake | Left trigger | Left trigger |
| Next countermeasure type | Left D-pad right | Left thumbstick click |
| Clear all targets | Hold B, or View → Aircraft | Hold B, or View → Aircraft |
| Fire selected weapon | Unassigned | Unassigned |
| Native option wheel, free hand | Thumbstick click | Thumbstick click |
| Tactical map | B with stick released | B with stick released |
| Outside view | Quick wheel → OUTSIDE VIEW | Quick wheel → OUTSIDE VIEW |
| Back to the cockpit from outside | B | B |
| View menu | Left View, or wheel → VR MENU | Physical left Menu, or wheel → VR MENU |
| Reopen menu during Edit layout | Either thumbstick click | Either thumbstick click |

The map remains available after a crash; View opens the recovery map outside a usable cockpit. F9 is the keyboard fallback. Grip, trigger pointer clicks, thumbstick yaw and throttle auxiliary axes retain their existing behavior.

With left-handed HOTAS, role-based actions follow the stick or throttle. The physical left Menu stays the menu button on Touch; its right system button is reserved by the runtime. The guide shows the actual button names for your handedness.

## Edit in the headset

**View** groups flight controls, cockpit layout, display settings and feedback.
Common pages, including **Look direction cue**, open directly from its home page.
Checkboxes switch settings on or off; drag a slider to change the value shown
beside its label. Highlighted choices show the current mode. These settings save
as you change them. Layout placement remains a separate preview with explicit
**Save** and **Cancel**; viewing a settings page does not change a saved layout.
One hand owns the menu pointer. Pointing the other hand at a menu does not take
over; press a button on that hand to switch. Trigger clicks still select the
pointed control. A press or slider drag stays with its starting hand through
release, and the last chosen hand is retained when reopening menus.

**View → Cockpit → Seat → Head clearance** clears nearby seat geometry when it
obstructs your view. New settings start enabled at **25 cm**, adjustable from
**5–40 cm** on the same page. Saved preferences are retained. Only eligible opaque
seat meshes are affected; glass and unsupported cockpit models remain unchanged.

1. Open **View → Controls → Bindings** or **Settings → Controls → Visual VR Controller Bindings → OPEN**. Choose Left or Right, then select a callout beside the controller image to inspect its assignments, or use the action groups below.
2. Leave **Preset: Auto** for detection, or select Frame / Touch explicitly. Each keeps its own saved bindings.
3. Choose **Weapons & targets**, **Flight & defense**, or **Menu, map & view**.
4. Choose an action, select its hand and button, then **Save binding**. You can select the stick/throttle role or a fixed left/right hand. Unsupported buttons are disabled.
5. If the button is already used, choose another or explicitly replace the listed assignments. Cancel leaves your saved binding intact.
6. **Undo last change** on the bindings page restores the previous edit, including displaced assignments or a default reset. Each preset has its own one-step undo for the current game session.

Map may share a flight button because it yields to a held handle. View requires its own button. Free-hand thumbstick click is reserved for the wheel; it remains assignable to held-handle actions. Gear, radar, flight assist, hover assist and Fire selected weapon may also be assigned; they start unassigned. Grip and flight axes stay under **View → Controls**, separate from button bindings. **Restore defaults** changes only the selected controller preset after confirmation.

Existing Frame custom bindings are retained. Switching between controller families does not overwrite either saved layout. Standard Touch and its Plus/Pro variants have input-profile support; new hardware still needs a real headset check. Trackpad-only Vive layouts and controller-free hand tracking are not covered by this preset.

Nav lights may be assigned like gear and radar. **Change view** and **Zoom view** (under Menu, map & view) both start unassigned: **Change view** switches between the cockpit and the outside view (works with free hands, needs its own button, and cannot use trigger or thumbstick click), while **Zoom view** holds a binocular zoom (configurable under **VR View → Zoom Magnification** in BepInEx config, 2.5× by default) while gripping the assigned handle in cockpit/outside view or as a non-trigger/non-stick-click button in spectator view. On Steam Frame the right **Menu** button is free by default and can be chosen for any action.

## Outside view

Click a free thumbstick in the cockpit and choose **OUTSIDE VIEW**, or use **View → Aircraft → Outside view**. The camera becomes the game's orbit camera around your aircraft, in full VR, and you keep flying.

The thumbsticks sit as on the game's own gamepad layout, the same for either handedness. The outside view is for looking at the aircraft while keeping it under control, not a second cockpit: there is no rudder and the throttle stays where you left it.

| Control | Does |
| --- | --- |
| Left thumbstick | Flight stick: back for nose up, left/right to roll |
| Right thumbstick | Looks around the aircraft |
| Either grip held + right thumbstick | Camera closer (up) or farther (down) |
| Right trigger, A and other buttons | As bound: guns, weapon release and the rest |
| B on the stick hand | Back to the cockpit |
| Thumbstick click | Quick wheel, with **COCKPIT VIEW** |

Buttons act as bound, without a handle to hold: with the default layout the right trigger fires guns and A releases the selected missile or bomb, exactly as in the cockpit. Two buttons are spoken for out there, thumbstick click and the stick hand's B (the way back), so bindings on them do not act. The wheel opens only when the clicked thumbstick is centred, so pushing hard through a turn cannot pop it open. A thumbstick already pushed, or a grip already squeezed, when the view starts or a menu closes does nothing until it has been let go once, so the hand that was holding a virtual handle does not start zooming. The first three times, the game's message feed lists these controls.

Thumbstick flight needs motion controls on. With them off, the outside view, **B** and the wheel work the same, and the thumbsticks keep their spectator roles (right orbits, left changes distance).

## Controllers and labels in the menus

The VR menus (main menu, mission select, multiplayer, settings), the aircraft selection screen and the full-screen map show your controllers. The model is the one SteamVR installs for that controller, read from your PC and placed on the tracked hand: Steam Frame, Quest 2, Quest 3 (Touch Plus) or Quest Pro. A plain Touch layout is shown as Quest 2. NOVR ships no controller model, so nothing appears if SteamVR's files are missing.

Raise a controller toward your face to see its labels. Each has a line that runs to the button itself and ends with a bead on its surface; a trigger under the controller is reached round the side, not through the top. A button turns white on the model while you press it (**VR Menus → Controller Press Highlight**). The labels say what the controller does on the screen you are on, and nothing about flying:

| Screen | Trigger | Thumbstick |
| --- | --- | --- |
| VR menus, hand with the pointer | Select | Up / down: scroll |
| VR menus, other hand | Take the pointer | no label |
| Aircraft selection, hand with the pointer | Select | Up / down: scroll; Click: quick wheel |
| Aircraft selection, other hand | Take the pointer | Push, release: TELEPORT; Pull back: bring menu here; Click: quick wheel |
| Full-screen map | Select, or Take the pointer | Move map on one, Up / down: zoom map on the other (swapped when left-handed); Click: quick wheel |

At aircraft selection the left thumbstick also carries "Left / right: snap turn", whichever hand holds the pointer. On the map the button you have bound to Map (B by default) is labelled "Close map". No other face button, grip or bumper has a label on these screens. In a cockpit, the controllers replace the pilot's gloves while the full-screen map is open. **VR Menus → Controller Models** and **Controller Tooltips** in the BepInEx config turn the models and the labels off.

## Walking around the aircraft

At aircraft selection the hand that is not holding the menu pointer can walk you around the aircraft, and its thumbstick label says so.

| Thumbstick, free hand | Does |
| --- | --- |
| Push forward and hold | Shows an aiming arc from that controller |
| Let go | Teleports to where the arc lands |
| Pull back, then let go | Brings the menu to you, three metres ahead of where you are looking |
| Swing to the opposite side | Cancels |
| Left thumbstick: flick left or right | Snap turn, 45 degrees a flick (**VR Menus → Snap Turn Degrees**, 15 to 90) |

The menu and the aircraft stay in place while you walk, so the menu is never in the way; it moves only when you call it, and stays where you called it. A snap turn turns the view about your head, so you stay on your spot; when the left hand is the walking hand, a turn waits until it is not aiming. The arc turns red where you cannot stand: nothing under it, or a surface too steep. A spot beyond the boundary circle around the aircraft is pulled back onto the circle. Your eyes are 1.7 m above the surface you land on. Pressing a button on the walking hand makes it the pointer hand, and the other hand then walks. Leaving the selection screen undoes the walk and the turns and puts the menu back. **VR Menus → Walk Around Aircraft** turns it off.

## Hand option wheel

Outside a cockpit, the wheel offers **VR MENU**, **GAME MENU** and **OPEN MAP / CLOSE MAP**. It adds **COCKPIT VIEW** while you fly from the outside view, and **FREE CAMERA** while you follow a unit as a spectator; with nothing followed, the right stick looks and the left stick flies the free camera, ten times faster with a grip held. On the full-screen map, the left thumbstick moves the map and the right zooms it (swapped when left-handed), and a label above each thumbstick says so while the laser is on the map. The default **B** binding on Frame and Quest also opens/closes the map while spectating; closing keeps your current target. Map controls remain available when the controller pointer is disabled.

Release that hand’s flight handle, then click its thumbstick. The game wheel sits just above the thumbstick, tilted 25° toward the pilot for readability. It stays fixed to the controller as you move your hand. Deflect the stick to highlight an option and return it to center to select. Clicking again closes without selecting, including while an option is highlighted. Trigger switches between the native Options and Weapons pages; recenter before choosing on the new page. The opposite hand can keep flying. **GAME MENU** opens the game's menu; **VR MENU** opens NOVR settings without needing the physical Menu button, which Steam Link may consume on Quest.

Selecting **Eject** shows a red eject symbol in the center of the wheel. Keep the thumbstick centered and hold a fresh stick-click for **1.2 seconds** to confirm. The ring expands and fills as vibration builds on that hand. Releasing early resets the hold; tilting the stick or pressing trigger cancels. Tracking loss, a menu or leaving the cockpit also cancels. Other wheel actions still select on return to center.

## Grip and layout

The cockpit map follows your aircraft. The map face ignores taps, so steering, the hand wheel and gaze selection keep their usual bindings. Open the full-screen tactical map to pan, zoom and issue orders.

The stick takes your wrist angle at grab as neutral. The default stop is **15°** in each pitch and roll direction. The visible grip follows your tilt all the way to the stop. The response curve and center deadzone shape the flight command alone. Adjust **View → Controls → Stick → Stick sensitivity** to change the stop. The yaw setting is independent.

In **View → Controls**, choose **Hold** or **Toggle** independently for stick and throttle. Toggle holds after one squeeze and releases on the next. Tracking loss, menus or moving far from a handle releases it.

The View menu opens on **Quick view**. Its sidebar stays visible across settings pages. The controller guide and menu position are available in the footer. **Cockpit → Panels** switches directly between Map, Weapons and Kill feed. Only Map and Kill feed are initially visible. **Edit layout → thumbstick click → Apply panel preset** previews the defaults for your aircraft, keeping seat and handles in place. Saving commits the preview. Cancel restores the previous layout.

**Cockpit → Profiles** contains three slots for the current aircraft’s seat, handles and HUD widgets. Existing layouts stay in Slot 1. Load a slot, edit, then save to the named aircraft and chosen slot. Cancel discards the preview. There are no cross-aircraft shared profiles. During a two-corner widget grab, move and tilt both hands while changing their separation to translate, rotate and resize together; roll remains locked.

During **Edit layout**, click either thumbstick to reopen **Save / Cancel / Continue moving** directly. This replaces the wheel while editing, works while holding a widget, and keeps your unsaved positions. It also works with virtual motion controls off.

For the map, horizontal and vertical corner separation change its width and height independently. This changes the visible area without stretching terrain or unit icons. The shape is saved with the aircraft's selected profile slot.

Read thrust on the aircraft instruments. The lever follows your hand and the MIL detent still gives tactile feedback.

The look-direction cue has size, shape, opacity, visibility and vertical-position settings under **View → HUD & aim → Look cue**, also available in **Settings → HUD → VR Look Direction Cue**. Position is measured above/below the centre of vision and adjusts both the cue and the target-selection ray. Reset restores the defaults. In Near targets mode, already-selected targets do not activate the cue; it appears only when another selectable target is nearby.

In VR cockpit view, a target-select tap chooses among the eligible markers inside
the cue's acquisition cone. By default the game's own ranking decides, exactly as
on a flat screen: threat and opportunity for the selected weapon, divided by range
and by the squared distance from the cue. A unit near the centre of the cue still
counts for more, but a clearly higher threat a little off-centre wins. **View →
HUD & aim → Targeting** offers three alternatives: **Nearest** (closest
to the centre of the cue), **Units first** (aircraft, ground units and ships
before missiles) and **Aircraft first**. Moving the cue up or down moves the
targeting ray with it; size, shape and opacity do not change aim. Friendly units
are left out unless **Cue friendly units** is on, and native target filters and
tactical-map selection are unchanged.

**Tap and hold.** Nuclear Option 0.35 uses **Button Hold Delay** under Settings → Controls. Tap Select to choose one eligible target in the cue. Hold to select the eligible group. Tap Unselect to remove the latest target or hold to clear the selection. Releasing a completed hold does not issue a second command. Losing tracking or entering a menu cancels pending gestures.

**One fire button.** The default layout keeps guns on the trigger and missile or
bomb release on A, so guns stay available with a missile selected. If you would
rather have the game's single fire button, assign **Fire selected weapon** under
**Weapons & targets** and leave **Guns** and **Missile / weapon release**
unassigned. It fires whatever is selected, with the game's own safety, lock and
salvo rules.

A white outline and brief pulse mark entry into the stick or throttle grab range; the stronger grab cue confirms attachment and the outline disappears. Default grab reach is 15 cm (formerly 12 cm); custom distances are retained. MIL detent holds just below the native afterburner boundary.

MIL detection covers the game's turbojet and turbofan engines, including mods based on those engine types. Engines without an afterburner have no MIL notch. Helicopter collective travel stays continuous: lift to increase the command and lower to decrease it. The complete lever pivots beneath and behind its grip; the saved grip position and configured lift distance remain unchanged.

Sliding the throttle or collective gives a light tick for every 5% of travel and, at idle, a second pulse right after the end-stop pulse; full power keeps its single pulse. A lever grabbed while already at idle does not pulse until it has been raised and brought back.

Stick-limit feedback briefly grows stronger near full pitch, roll or twist input, then stops completely within 0.45 seconds. Holding a tight turn stays silent. Release the grip or ease below 70% travel for a moment to rearm the cue. It uses the normal haptic-strength setting.

Physical stick twist now defaults to a separate **15% yaw deadzone** (4.5° at the default 30° yaw range). Pitch/roll retain their 6% default; the horizontal thumbstick keeps its own existing deadzone. Adjust twist deadzone under **View → Controls**.

While holding the throttle or collective, move its thumbstick up/down to adjust the aircraft’s auxiliary control: nozzle tilt, wing sweep or pusher fans. On the Ibis, turn Flight Assist off to retain a manual fan setting; enabled assist resumes native automatic control. Aircraft without an auxiliary system ignore this input.
