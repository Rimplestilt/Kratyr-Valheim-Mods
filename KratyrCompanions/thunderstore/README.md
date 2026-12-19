# Kratyr Companions

Train a wolf, lead a band of tamed enemies, sustain magical summons or build a golem from parts. Each companion develops its own traits, skills and bond with you. Take a party exploring, lend a companion to a friend or give the whole group orders with a Command Staff.

For the full experience, we **highly recommend** [Kratyr Taming](https://thunderstore.io/c/valheim/p/LiminalModding/Kratyr_Taming/). It adds more creatures to tame, feeding troughs, saddles and mounted travel. Both mods work independently.

## Your first companion

- Press **C** while looking away from creatures to open the roster. Select **Compendium**, or choose **Kratyr Compendium** from the pause menu. Open **Getting started** for guides to taming, summoning and building your first golem.
- Open **Nearby** and select a creature to check whether you can claim it or ask it to follow. The **Creature Book** shows its abilities, temperament and training.
- Craft a **Shepherd's Command Staff** at a workbench with 6 Wood and 2 Leather Scraps. Equip it, left-click a follower to mark it and right-click to choose an order. Shift-click the staff in your inventory to put it in the dedicated slot. Press **Z** to draw or stow it.

## Party controls

Select a creature to use its book beside the roster. Find your summons under Claimed, or filter Nearby by Fits party. Use Orders for the group. Swap planning is a preview. Stop each outgoing follower separately before adding the new one.

In Settings, click Follower Colors to open the palette over your current page. Click the button again or anywhere outside to dismiss it. Under Menus, preview the new size and select Keep within 15 seconds. The local console command kratyr_ui_reset restores automatic scaling, 100 percent preference and screen margins.

New hosts start with weighted parties. Leadership grants one command point initially, 16 at level 100 and 22 at level 500. You can have up to eight active followers by default. Hosts can set `WeightedFollowers` to false for classic slots. Star pricing is off by default. With `StarPricing = PerStar`, each star adds 0.1 points. At a budget of 8, a total of 8.9 still works. At 9, most orders and mounting lock until you reduce your party.

A claimed mount joins your party when there is room. If it takes you over capacity, you can travel but cannot issue orders or attack manually. A shared mount following another handler counts against their budget until that handler ends Follow. It then counts against yours while you ride. All peers need matching builds.

## Grow your party

Develop Leadership and specialize as a **Summoner**, **Beastmaster**, **Warden** or **Artificer**. Train attributes through practice, choose where to invest points and learn which traits suit each role.

Open **Player > Chronicle** to track milestones, claim rewards and remember fallen companions. The searchable Compendium includes creature discoveries, trait lists, attributes and bookmarks. Use **Q** and **E** to revisit articles.

## Installation and multiplayer

Back up your world and characters before upgrading. The expanded Chronicle and training records require the new version. To downgrade, restore the matching backup.

This release targets **Valheim 1.0.32** and **BepInExPack Valheim 5.4.2360**. BepInExPack is required. Install the same release on the host or dedicated server and every participating client. Keep prefab exclusions and extra summon lists consistent across peers.

The health bridge validates StarLevelSystem 1.34.0, 1.35.0, 1.36.0, 1.36.1, and 1.37.1. A provider mismatch or pending multiplayer settings sync can pause HP recalculation. Saved creature progression is retained, and valid bonuses are recalculated when support returns.

Install **Jötunn** on all peers for Leadership, specializations and recall tools. Without it, disable Leadership on the host to use the fixed follower cap, or configure BaseFollowerSlots for level zero.

Medal rewards keep your medals intact. Multiplayer hosts can enable **Trust portable medal saves** to allow claims from character saves, including progress earned in other worlds. Enable this only if you trust joining players.

Join the [Kratyr Discord](https://discord.gg/EtU3YtV97t) for help, feedback and release news.

Development and documentation used AI assistance. Maintained by **liminalroar**. Recall visuals reuse Valheim models at runtime.
