-- Expanding AnS (generated Equip Spell)
local s,id=c199551,199551
function s.initial_effect(c)
	local equip=Effect.CreateEffect(c)
	equip:SetType(EFFECT_TYPE_ACTIVATE)
	equip:SetCategory(CATEGORY_EQUIP)
	equip:SetCode(EVENT_FREE_CHAIN)
	equip:SetProperty(EFFECT_FLAG_CARD_TARGET)
	equip:SetTarget(s.target)
	equip:SetOperation(s.equip)
	c:RegisterEffect(equip)
	local limit=Effect.CreateEffect(c)
	limit:SetType(EFFECT_TYPE_SINGLE)
	limit:SetCode(EFFECT_EQUIP_LIMIT)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	limit:SetValue(function(_,tc) return Era.IsFemale(tc) end)
	c:RegisterEffect(limit)
	local add=Era.Anusphere.equipEffect
	add(c,EFFECT_UPDATE_ATTACK,-800)
	add(c,EFFECT_DIRECT_ATTACK,1)
	add(c,EFFECT_CANNOT_BE_BATTLE_TARGET,1)
	add(c,EFFECT_ERA_AROUSED,1)
	add(c,EFFECT_ADD_SETCODE,SET_SEEDBED,s.zero)
	add(c,EFFECT_DISABLE,1,s.zero)
	add(c,EFFECT_DISABLE_EFFECT,1,s.zero)
	local battle=Effect.CreateEffect(c)
	battle:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	battle:SetRange(LOCATION_SZONE)
	battle:SetCode(EVENT_DAMAGE_STEP_END)
	battle:SetOperation(s.battle)
	c:RegisterEffect(battle)
	local recycle=Effect.CreateEffect(c)
	recycle:SetType(EFFECT_TYPE_IGNITION)
	recycle:SetRange(LOCATION_GRAVE)
	recycle:SetCondition(function(_,tp) return Era.MC.has(tp,99550) or Era.MC.has(1-tp,99550) end)
	recycle:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return c:IsAbleToDeck() end
		Duel.SetOperationInfo(0,CATEGORY_TODECK,c,1,tp,LOCATION_GRAVE)
	end)
	recycle:SetOperation(function(e,tp)
		if c:IsRelateToEffect(e) and Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0
			and c:IsLocation(LOCATION_DECK) then Era.MC.create(tp,LOCATION_HAND,1,79846) end
	end)
	c:RegisterEffect(recycle)
end
function s.zero(e)
	local tc=e:GetHandler():GetEquipTarget()
	return tc and tc:GetAttack()==0
end
function s.valid(tc)
	return Era.FemaleFilter(tc) and tc:GetAttack()>=50
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and s.valid(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.valid,tp,LOCATION_MZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	Duel.SelectTarget(tp,s.valid,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,tp,0)
end
function s.copy(tc)
	return tc:IsCode(id) and not tc:IsDisabled()
end
function s.equip(e,tp)
	local c,tc=e:GetHandler(),Duel.GetFirstTarget()
	if not c:IsRelateToEffect(e) then return end
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsControler(tp) or not s.valid(tc) then
		Duel.SendtoGrave(c,REASON_RULE)
		return
	end
	local prior=tc:GetEquipGroup():FilterCount(s.copy,nil)
	-- The new Equip Spell's stat modifier becomes active after resolution.
	local depleted=tc:GetAttack()<=800
	if not Duel.Equip(tp,c,tc) then return end
	if prior>0 then Era.Trigger(c,"expand",tc,prior,tc) end
	if depleted then Era.Trigger(c,"burst",tc,prior+1,tc) end
end
function s.battle(e,tp)
	local c=e:GetHandler()
	local tc=c:GetEquipTarget()
	if not tc or tc~=Duel.GetAttacker() then return end
	-- One pair of events per attacker, even when several copies are equipped.
	local copies=tc:GetEquipGroup():Filter(s.copy,nil)
	if copies:GetFirst()~=c then return end
	Era.Trigger(c,"attack_expand",tc,#copies,tc)
	Era.Trigger(c,"attack_burst",tc,#copies,tc)
end
