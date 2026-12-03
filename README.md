 # Virtual Chemistry Experience (VCXP)

VCXP is a small Windows Forms application for building molecules by hand. Drop atoms onto a canvas, drag them next to each other to form bonds, and the app tells you what you built – from a local molecule list or, optionally, from PubChem.

Features
14 elements: H, O, N, C, Cl, S, Co, Na, Zn, P, Al, U, F, Si – each with its own color, size and maximum number of bonds.
Drag-to-bond: release an atom close to another one and a bond is created, as long as both atoms still have free bonds.
Metals bounce: metals (Co, Na, Zn, Al, U) cannot bond with each other. If you push two metals on top of each other they bounce apart. Metal–nonmetal bonds (for example NaCl) work normally.
Molecule recognition: the formula of every connected group is matched against molecules.dat and the name is drawn above the molecule. Unmatched structures show as Unknown Structure.
OMVT (online lookup): with OMVT turned on, unknown formulas are looked up on PubChem and the best-known compound name is shown.
Spring physics: optional spring simulation that pulls bonded atoms toward a natural bond length.
Recent elements: the 9 buttons at the top always hold the 9 most recently used elements; the + button opens the full element list.
Save / Open: experiments are stored in .vcxp files.
File association: double-clicking a .vcxp file opens it in VCXP.
Controls
Action	How
Add an atom	Click an element button (or pick one from +) – the atom appears in the center
Move an atom	Left-click and drag
Move a whole molecule	Hold Ctrl while dragging an atom
Create a bond	Release an atom near another atom
Break an atom's bonds	Right-click the atom
Delete	Drag an atom (or, with Ctrl, a molecule) onto the Delete area at the top right and confirm
Toggle spring physics	Spring: ON / OFF button
Toggle online lookup	OMVT: ON / OFF button
Save	Save button or Ctrl+S
Open	Open button or Ctrl+O
Elements
Symbol	Element	Max bonds	Metal
H	Hydrogen	1	–
O	Oxygen	2	–
N	Nitrogen	3	–
C	Carbon	4	–
Cl	Chlorine	1	–
S	Sulfur	2	–
Co	Cobalt	2	yes
Na	Sodium	1	yes
Zn	Zinc	2	yes
P	Phosphorus	3	–
Al	Aluminium	3	yes
U	Uranium	6	yes
F	Fluorine	1	–
Si	Silicon	4	–
Files

Next to the application (VCXP.exe):

File	Purpose
molecules.dat	Local molecule list used for recognition
recent.dat	The 9 most recently used elements (created automatically)
vcxp_associate.bat	Registers .vcxp files with VCXP
vcxp_remove_assoc.bat	Removes that registration again
molecules.dat format

One molecule per line: element counts, then =, then the display name.

H:2,O:1=Water (H₂O)
C:1,Na:2,O:3=Sodium Carbonate (Na₂CO₃)

Elements inside a line must be alphabetically sorted (C:1,Na:2,O:3, not Na:2,C:1,O:3), because the app builds the same sorted key when it recognizes a molecule. Keep the file in the same folder as VCXP.exe.

.vcxp format

A .vcxp file is plain JSON, so you can open it in any text editor. It stores:

the Spring and OMVT state,
every atom (element and X/Y position),
all bonds,
how many atoms of each element are present,
the molecules that were recognized when saving (informational only – they are recalculated when a file is opened).
.vcxp file association

Build and run
Windows with the .NET SDK (Windows Forms project, net8.0-windows or newer).
Open the project in Visual Studio and press F5, or run dotnet run in the project folder.
Copy molecules.dat to the output folder, or set it to Copy to Output Directory → Copy if newer in the project.
The PubChem lookup needs an internet connection; everything else works offline.
Notes and limitations
Recognition is based on the formula only. Isomers cannot be told apart, so the PubChem result is the best-known compound with that formula, not necessarily the exact structure you built.
Bonds are drawn as simple single bonds; bond order and geometry are not modeled.
PubChem allows only a few requests per second. VCXP asks once per structure and catches the result.
Project structure
File	Contents
Program.cs	Entry point; handles the startup file and file association
Form1.cs	UI, drawing, physics, recognition, PubChem lookup, save/load
ChemistryModels.cs	ElementType and the Atom class

VCXP (c) Copyright 2026 Lion-A Softwares
This program comes with ABSOLUTELY NO WARRANTY, using it is your responsibility.
Read LICENSE.txt or GNU GPLv3 (GNU IS NOT UNIX GENERAL PUBLIC LICENSE version 3)

Thanks, Mr. Cobalt
Communicate : mrcobalt.info@gmail.com
