--惑乱魔カズーラ / Wakuranma Nepenthes
local s,id=GetID()
local SET_WAKURANMA=SET_WAKURANMA or 0xe7b
function s.initial_effect(c)
	--① Quick: negate opponent field monster effect; if marked, equip or stamp+negate
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_NEGATE+CATEGORY_EQUIP+CATEGORY_POSITION)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e1:SetCode(EVENT_CHAINING)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCondition(s.negcon)
	e1:SetTarget(s.negtg)
	e1:SetOperation(s.negop)
	c:RegisterEffect(e1)
	--② Attack target: Insect Mark + Defense (or Meat Armor)
	Era.Wakuranma.RegisterLowerAttack(c,id,8,function(hc)
		return hc:GetEquipGroup():IsExists(Card.IsType,1,nil,TYPE_MONSTER) and 1 or 0
	end)
	--③ GY trigger when opponent summons: SS self and stamp mark
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_SUMMON_SUCCESS)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCountLimit(1,id)
	e3:SetCondition(s.spcon)
	e3:SetTarget(s.sptg)
	e3:SetOperation(s.spop)
	c:RegisterEffect(e3)
	local e3b=e3:Clone()
	e3b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e3b)
	--④ End Phase reaction for equipped monsters
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(s.reacop)
	c:RegisterEffect(e4)
end
function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsAttackPos() or c:IsStatus(STATUS_BATTLE_DESTROYED) then return false end
	return rp==1-tp and re:IsActiveType(TYPE_MONSTER) and re:GetActivateLocation()==LOCATION_MZONE
		and Duel.IsChainNegatable(ev)
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local rc=re:GetHandler()
	local hadMark=rc and rc:IsLocation(LOCATION_MZONE) and Era.Wakuranma.HasAny(rc)
	Duel.NegateActivation(ev)
	if hadMark and rc:IsLocation(LOCATION_MZONE) and rc:IsFaceup() then
		if Era.IsGendered(rc) then Era.Trigger(c,"negate_marked",rc,0,c,tp) end
		if c:IsRelateToEffect(e) and c:IsFaceup() and Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
			local def=math.max(0,rc:GetBaseDefense())
			if Duel.Equip(tp,rc,c,true) then
				local e1=Effect.CreateEffect(c)
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_EQUIP_LIMIT)
				e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				e1:SetValue(function(e,tc) return tc==c end)
				rc:RegisterEffect(e1)
				if def>0 then
					local e2=Effect.CreateEffect(c)
					e2:SetType(EFFECT_TYPE_EQUIP)
					e2:SetCode(EFFECT_UPDATE_DEFENSE)
					e2:SetValue(def)
					e2:SetReset(RESET_EVENT+RESETS_STANDARD)
					rc:RegisterEffect(e2)
				end
				if Era.IsGendered(rc) then Era.Trigger(c,"negate_equip",rc,0,c,tp) end
			end
		else
			Era.Wakuranma.AddBit(rc,8)
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			rc:RegisterEffect(e1)
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			rc:RegisterEffect(e2)
			if Era.Gender(rc)==ERA_GENDER_FEMALE then
				Era.Trigger(c,"negate_release_f",rc,0,c,tp)
			elseif Era.HasPenis(rc) then
				Era.Trigger(c,"negate_release_m",rc,0,c,tp)
			end
		end
	elseif rc and Era.IsGendered(rc) then
		Era.Trigger(c,"negate_unmarked",rc,0,c,tp)
	end
	if c:IsRelateToEffect(e) and c:IsAttackPos() then
		Duel.ChangePosition(c,POS_FACEUP_DEFENSE)
	end
end
function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(Card.IsControler,1,nil,1-tp)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local tc=eg:Filter(function(mc) return mc:IsControler(1-tp) and mc:IsLocation(LOCATION_MZONE) and mc:IsFaceup() end,nil):GetFirst()
	if tc then Era.Wakuranma.AddBit(tc,8) end
	if Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0 and tc and Era.IsGendered(tc) then
		Era.Trigger(c,"gy_ambush",tc,0,c,tp)
	end
end
function s.reacop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local eq=c:GetEquipGroup():Filter(Card.IsType,nil,TYPE_MONSTER)
	for tc in aux.Next(eq) do
		if Era.Gender(tc)==ERA_GENDER_FEMALE then
			Era.Trigger(c,"equip_drain_f",tc,0,c,tp)
		elseif Era.HasPenis(tc) then
			Era.Trigger(c,"equip_drain_m",tc,0,c,tp)
		end
	end
end
