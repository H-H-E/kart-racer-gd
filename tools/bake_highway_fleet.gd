extends SceneTree

## One surface per vehicle or roadside obstacle. Local +Z is forward. UV.x selects
## the vehicle paint and UV.y sets emission. Bake once, never during racing.
const DEST := "res://assets/highway/"
const NAMES := ["fastback", "estate", "courier", "pursuit", "wreck", "barricade", "cargo"]
const BODY := Color.WHITE
const BLACK := Color("15132a")
const TRIM := Color("393550")
const GLASS := Color("283463")
const ALLOY := Color("9da9ce")
const RED := Color("ff153a")
const ICE := Color("8ff5ff")
const GOLD := Color("ffbf52")
var st: SurfaceTool

func _initialize() -> void:
	call_deferred("_bake")

func _bake() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DEST))
	for kind in NAMES.size():
		st = SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		match NAMES[kind]:
			"wreck": _wreck()
			"barricade": _barricade()
			"cargo": _cargo()
			_: _build(kind)
		st.index()
		st.optimize_indices_for_cache()
		var source := ImporterMesh.new()
		source.add_surface(Mesh.PRIMITIVE_TRIANGLES, st.commit_to_arrays())
		source.generate_lods(60.0, 25.0, [])
		var car := source.get_mesh()
		var err := ResourceSaver.save(car, DEST + NAMES[kind] + ".res", ResourceSaver.FLAG_COMPRESS)
		print(NAMES[kind], " triangles=", car.surface_get_array_index_len(0) / 3, " LODs=", source.get_surface_lod_count(0))
		if err != OK:
			quit(err)
			return
	st = null
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	for frame in 24:
		OS.delay_msec(8)
		await process_frame
	probe.call("CollectManagedResources")
	probe.free()
	quit()

func _face(a: Vector3, b: Vector3, c: Vector3, d: Vector3, color: Color, glow := 0.0) -> void:
	var normal := (c - a).cross(b - a).normalized()
	for point in [a,b,c,a,c,d] if c != d else [a,b,c]:
		st.set_color(color)
		st.set_uv(Vector2(-1.0 if color == GLASS else float(color == BODY), glow))
		st.set_normal(normal)
		st.add_vertex(point)

# Eight corners allow both a tapered roof and a raked windshield.
func _box(x: float, y: float, z: float, w: float, h: float, l: float, color: Color, glow := 0.0, taper := Vector2.ONE, rake := 0.0) -> void:
	var p: Array[Vector3] = []
	for level in 2:
		var f := taper if level else Vector2.ONE
		for v: Vector2 in [Vector2(-1,-1), Vector2(1,-1), Vector2(1,1), Vector2(-1,1)]:
			p.append(Vector3(x + v.x * w * f.x * .5, y + h * level - .45, z + v.y * l * f.y * .5 + rake * level))
	for j in 4:
		var k := (j + 1) % 4
		_face(p[j], p[k], p[k+4], p[j+4], color, glow)
	_face(p[4], p[5], p[6], p[7], color, glow)
	_face(p[3], p[2], p[1], p[0], color, glow)

func _wheel(side: int, z: float, rim: Color) -> void:
	var center := Vector3(side * .78, -.155, z)
	for i in 12:
		var a := TAU * side * i / 12.0
		var b := TAU * side * (i + 1) / 12.0
		var u := Vector3(0, sin(a), cos(a))
		var v := Vector3(0, sin(b), cos(b))
		var hub := center + Vector3(side * .108, 0, 0)
		var inset := center - Vector3(side * .108, 0, 0)
		_face(inset + u*.295, inset + v*.295, hub + v*.295, hub + u*.295, BLACK)
		_face(hub + u*.295, hub + v*.295, hub + v*.185, hub + u*.185, BLACK)
		_face(hub + u*.185, hub + v*.185, hub + v*.135, hub + u*.135, rim, .28)
		_face(hub + u*.135, hub + v*.135, hub, hub, ALLOY if i % 2 else TRIM)

# Small flush details use one outward-facing quad, including on distant LODs.
func _detail(x: float, y: float, z: float, w: float, h: float, color: Color, glow := 0.0) -> void:
	var center := Vector3(x,y-.45,z)
	var u := Vector3.RIGHT * w * .5 * signf(z)
	var v := Vector3.UP * h * .5
	_face(center-u-v,center-u+v,center+u+v,center+u-v,color,glow)

func _tail_lamps(model: int, side: int) -> void:
	# Place the insets just ahead of the housing plane. The larger lamp
	# silhouettes and shared material stay readable at the driving LOD.
	match model:
		0:
			_detail(side * .47, .515, -1.664, .46, .075, RED, 1.40)
			_detail(side * .24, .515, -1.665, .04, .075, BLACK)
		1:
			_detail(side * .68, .527, -1.664, .15, .15, RED, 1.40)
			_detail(side * .68, .595, -1.665, .15, .046, GOLD, 0.78)
		2:
			_detail(side * .70, .508, -1.664, .17, .103, RED, 1.35)
			_detail(side * .60, .493, -1.665, .04, .073, ICE, 0.45)
		3:
			_detail(side * .56, .521, -1.664, .27, .098, RED, 1.46)
			_detail(side * .71, .521, -1.665, .052, .098, GOLD, 0.80)
			_detail(side * .56, .511, -1.666, .265, .021, BLACK)

func _build(model: int) -> void:
	var van := model == 2
	var wagon := model == 1
	var cop := model == 3
	var belt := .91 if van else (.84 if wagon else .72)
	var roof := 1.59 if van else (1.39 if wagon else (1.23 if cop else 1.10))
	var accent := ICE if cop else (GOLD if wagon else Color("ff468e"))
	_box(0,.16,0,1.52,.25,3.04,BLACK)
	_box(0,.29,0,1.69,belt-.29,3.19,BODY,0,Vector2(.96,.98))
	_box(0,.37,0,1.71,.065,3.21,TRIM)
	_box(0,belt-.04,0,1.64,.045,3.14,BODY)
	var cabin_z := -.1 if van else (-.32 if wagon else -.13)
	var cabin_l := 2.82 if van else (2.32 if wagon else 2.08)
	var scale := Vector2(.93,.85) if van else (Vector2(.89,.76) if wagon else Vector2(.83,.53))
	var rake := -.13 if wagon or van else -.035
	if model == 0:
		scale.y = .45
		rake = .085
	if van:
		_box(0,belt,.842,1.56,roof-belt,.94,GLASS,.18,Vector2(.93,.64),-.17)
	else:
		_box(0,belt,cabin_z,1.56,roof-belt,cabin_l,GLASS,.18,scale,rake)
	_box(0,roof-.02,cabin_z+rake,1.57*scale.x,.065,cabin_l*scale.y+.03,BODY)
	_box(0,belt,-1.34,1.45,.035,.32,TRIM if cop else BODY)
	if van:
		_box(0,belt,-.53,1.58,roof-belt,1.98,BODY,0,Vector2(.94,.97))
		# Twin delivery doors and a wraparound sunset stripe.
		_detail(0,1.07,-1.542,1.44,.15,Color("ea3a65"),.28)
		_detail(0,1.15,-1.544,1.44,.055,GOLD,.65)
		_detail(0,1.12,-1.55,.035,.87,TRIM)
		_detail(-.13,.86,-1.55,.14,.048,BLACK)
		for side in [-1,1]:
			_detail(side*.36,1.36,-1.535,.57,.265,BLACK)
			_detail(side*.36,1.36,-1.54,.50,.21,GLASS,.12)
			_detail(side*.59,.84,-1.58,.078,.19,ALLOY)
	if model == 0:
		_box(0,belt+.18,-1.436,1.73,.065,.22,BLACK)
		_box(0,belt+.194,-1.554,1.62,.034,.019,accent,.9)
		# Louvers follow the rear glass rake, widening toward the deck.
		for i in 4:
			var t := .18 + i * .20
			var rear := cabin_z - cabin_l * .5 + t * (rake + cabin_l * .5 * (1.0 - scale.y))
			_box(0,lerpf(belt,roof,t),rear-.028,1.48*(1.0-.16*t),.026,.085,BLACK)
	if cop:
		_box(0,belt+.16,-1.46,1.72,.14,.28,BODY,0,Vector2(.94,.76),-.05)
		_detail(0,belt+.224,-1.63,1.52,.052,RED,1.10)
		_box(0,roof+.04,-.1,1.12,.07,.26,BLACK)
		_box(0,belt+.01,1.13,.85,.07,.49,BLACK)
		_detail(0,belt-.052,-1.606,.95,.065,ALLOY)
	if wagon:
		for z in [-.91, .04]:
			_box(0,roof+.098,z,1.37,.045,.07,ALLOY)
		_box(0,roof-.044,-1.39,1.48,.083,.28,BODY)
		_box(0,belt,-1.49,1.53,.067,.14,BLACK)
		_detail(0,belt-.094,-1.61,.34,.05,ALLOY)
		_detail(0,roof-.015,-1.535,.58,.035,RED,.84)
	_box(0,.26,-1.59,1.64,.13,.095,TRIM)
	_box(0,.46,-1.589,1.57,.21,.057,BLACK)
	_box(0,.45,-1.629,.36,.123,.023,GOLD,.68)
	_box(0,.335,1.592,1.56,.29,.052,BLACK)
	var grille_width := .74 if van else (.63 if wagon else .51)
	for row in 3:
		_detail(0,.414 + row * .068,1.622,grille_width,.021,ALLOY)
	_detail(0,.49,1.627,.12,.088,accent,.68)
	_detail(0,.326,1.626,1.61,.055,TRIM)
	_detail(0,.402,-1.647,1.46,.02,ALLOY)
	for side in [-1,1]:
		_wheel(side, -1.005, accent)
		_wheel(side, 1.02, accent)
		_box(side*.834,.49,0,.028,.058,3.08,accent,.42)
		_box(side*.853,belt+.02,.55,.17,.105,.15,BODY)
		_tail_lamps(model, side)
		_box(side*.539,.49,1.625,.39,.107,.024,ICE,1.25)
		_detail(side*.539,.544,1.641,.019,.109,TRIM)
		_detail(side*.62,.399,1.641,.155,.045,GOLD,.93)
		_detail(side*.49,.556,-1.65,.026,.112,BLACK)
		_detail(side*.67,.321,-1.643,.158,.035,RED,.65)
		_box(side*.825,belt-.114,-.13,.029,.044,.173,TRIM)
		if wagon:
			_box(side*.57,roof+.04,-.43,.06,.065,1.44,BLACK)
			_box(side*.695,belt,-1.432,.09,roof-belt,.14,BODY,0,Vector2(.95,.88),.15)
		if cop or model == 0:
			_box(side*.51,belt,-1.4,.075,.2,.085,BLACK)
			_box(side*.5,.198,-1.55,.2,.088,.13,ALLOY)
		if cop:
			_box(side*.752,belt,-1.34,.12,.34,.54,BLACK,0,Vector2(.76,.49),-.114)
			_box(side*.32,roof+.11,-.1,.45,.086,.2,RED if side>0 else ICE,1.3)
		if van:
			_box(side*.78,1.0,-.52,.042,.14,1.94,Color("ea3a65"),.28)
			_box(side*.78,1.14,-.52,.042,.055,1.94,GOLD,.55)
		else:
			var edge := Vector3(side*.785,belt-.45,cabin_z)
			var top := Vector3(side*.785*scale.x,roof-.45,cabin_z+rake)
			var dz: Vector3 = Vector3.BACK * .047 * side
			_face(edge-dz,edge+dz,top+dz,top-dz,BLACK)

# Stationary obstacles use the same y=0 road plane as the cars. Their
# painted faces point toward the driver, and stay distinct from pickups.
func _wreck() -> void:
	var ash := Color("443450")
	_box(0,.16,0,1.78,.39,3.44,ash,0,Vector2(.98,.95))
	_box(0,.52,-.21,1.73,.18,2.92,TRIM,0,Vector2(.94,.9),.06)
	_box(0,.70,-.12,1.61,.39,2.02,BLACK,0,Vector2(.83,.68),-.12)
	_box(-.12,1.04,-.23,1.44,.08,1.52,ash)
	_box(0,.23,-1.72,1.72,.13,.14,BLACK)
	_detail(0,.47,-1.742,1.66,.20,BLACK)
	_detail(0,.43,-1.75,.41,.112,ALLOY)
	for side in [-1,1]:
		_wheel(side,-1.09,TRIM)
		_wheel(side,1.08,TRIM)
		_detail(side*.59,.495,-1.755,.35,.114,RED,1.15)
		_detail(side*.765,.495,-1.758,.056,.12,GOLD,1.10)
		_box(side*.67,.65,-1.38,.115,.13,.15,BLACK)
		_box(side*.67,.78,-1.38,.13,.085,.14,GOLD,1.10)
	# Crooked trunk lid and a warning slash across the dark glass.
	_box(-.19,.66,-1.50,1.02,.073,.37,ash,0,Vector2(.91,.85),-.08)
	_detail(.1,.902,-1.14,.63,.066,RED,.95)

func _barricade() -> void:
	_box(0,.02,0,2.40,.28,1.08,TRIM,0,Vector2(.94,.71))
	_box(0,.3,0,2.23,.58,.72,BLACK,0,Vector2(.96,.86))
	_box(0,.86,0,2.23,.06,.69,GOLD,.38)
	# Parallel warning slashes are quads in the same surface as the base.
	for i in 6:
		var a := Vector3(-.84 + .346*i,-.098,-.37)
		var b := a + Vector3(-.18,.447,0)
		var right := Vector3.RIGHT * .165
		_face(a+right,b+right,b,a,GOLD,.72)
	for side in [-1,1]:
		_box(side*.92,.92,0,.145,.1,.19,RED,1.22)
		_detail(side*.93,.147,-.55,.28,.086,ICE,.8)

func _cargo() -> void:
	# A fallen freight case with reinforced feet, webbing and a label.
	var orange := Color("dd5926")
	_box(0,.012,0,1.37,.18,1.55,TRIM)
	_box(0,.18,0,1.38,.45,1.56,orange,.21)
	_box(0,.61,0,1.4,.072,1.6,BLACK)
	_detail(0,.41,-.79,.42,.21,Color("ffeac4"),.52)
	_detail(0,.44,-.798,.29,.041,BLACK)
	_detail(-.061,.37,-.798,.17,.026,BLACK)
	for side in [-1,1]:
		_box(side*.445,.06,0,.115,.64,1.62,GOLD,.51)
		_detail(side*.445,.43,-.82,.15,.15,BLACK)
		_detail(side*.445,.43,-.825,.092,.068,ALLOY)
		_box(side*.64,.035,0,.1,.165,1.56,BLACK)
