local s,id,T=c39706,39706,Era.Tentacle
function s.initial_effect(c)
	T.deploy(c,function(tp) return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end)
	local e=Effect.CreateEffect(c)
	e:SetType(T.trigger)
	e:SetCode(EVENT_DESTROYED)
	e:SetProperty(EFFECT_FLAG_DELAY+EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_DAMAGE_STEP)
	e:SetCondition(function(e) return e:GetHandler():IsPreviousLocation(LOCATION_ONFIELD) and e:GetHandler():IsReason(REASON_EFFECT+REASON_BATTLE) end)
	e:SetTarget(s.target)
	e:SetOperation(s.weaken)
	c:RegisterEffect(e)
	T.effect(c,3,T.watch,EVENT_PHASE+PHASE_STANDBY,LOCATION_GRAVE,s.equip,s.canEquip)
	for _,v in ipairs({{EFFECT_SET_POSITION,POS_FACEUP_DEFENSE},{EFFECT_DISABLE},{EFFECT_DISABLE_EFFECT},{EFFECT_ADD_SETCODE,SET_SEEDBED}}) do
		T.single(c,v[1],v[2],nil,EFFECT_TYPE_EQUIP)
	end
	T.effect(c,4,EFFECT_TYPE_IGNITION,nil,LOCATION_SZONE,s.attach,s.canAttach)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) and Era.FemaleFilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	Duel.SelectTarget(tp,Era.FemaleFilter,tp,0,LOCATION_MZONE,1,1,nil)
end
function s.weaken(e,tp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
	local n=Duel.GetMatchingGroupCount(function(c) return T.card(c) or Era.IsSeedbed(c) end,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,nil)
	T.apply(e:GetHandler(),tc,EFFECT_UPDATE_DEFENSE,-200*n,T.turn)
	Era.Trigger(e:GetHandler(),"larva_weaken",tc,20+50*n)
end
function s.host(c,atk) return c:IsFaceup() and not c:IsType(TYPE_LINK) and c:GetDefense()<=atk end
function s.canEquip(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(s.host,tp,0,LOCATION_MZONE,1,nil,e:GetHandler():GetTextAttack())
end
function s.equip(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local tc=T.select(tp,HINTMSG_EQUIP,s.host,0,LOCATION_MZONE,1,1,nil,c:GetTextAttack()):GetFirst()
	if tc and T.equip(c,tp,c,tc) then
		-- JP 39706 L266-278: branch on original DEF/ATK (1: DEF<=200 & ATK<=200, 2: DEF<=200 & ATK>200, 3: DEF>200).
		local tag=tc:GetTextDefense()>200 and 3 or (tc:GetTextAttack()<=200 and 1 or 2)
		Era.Trigger(c,"larva_bind",tc,tag)
	end
end
function s.xyz(c) return c:IsFaceup() and c:IsType(TYPE_XYZ) end
function s.canAttach(e,tp)
	local tc=e:GetHandler():GetEquipTarget()
	return tc and tc:GetAttack()>=500 and Duel.IsExistingMatchingCard(s.xyz,tp,LOCATION_MZONE,0,1,nil)
end
function s.attach(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not s.canAttach(e,tp) then return end
	local host=c:GetEquipTarget()
	local tc=T.select(tp,HINTMSG_FACEUP,s.xyz,LOCATION_MZONE,0,1,1,nil):GetFirst()
	local n=Era.AddXyzMaterial(tc,tp,math.floor(host:GetAttack()/500))
	-- JP 39706 L341: the equipped Seedbed host is the victim tormented by worms, not the friendly Xyz receiving materials.
	if n>0 then Era.Trigger(c,"larva_feed",host,50*n) end
end
