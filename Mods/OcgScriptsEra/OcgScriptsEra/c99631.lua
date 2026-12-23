local s,id=GetID()
local M=Era.MC

function s.initial_effect(c)
	local activate=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,id+EFFECT_COUNT_CODE_OATH,s.resolve)
	activate:SetTarget(s.target)
	c:RegisterEffect(activate)
	local hand=Effect.CreateEffect(c)
	hand:SetType(EFFECT_TYPE_SINGLE)
	hand:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	hand:SetCondition(function(e)
		local field=Duel.GetFieldCard(e:GetHandlerPlayer(),LOCATION_FZONE,0)
		return field and field:IsFaceup() and field:IsCode(79810,79850)
	end)
	c:RegisterEffect(hand)
end

function s.counter(tc,tp)
	return tc:GetCounter(0x1)>0 and tc:IsCanRemoveCounter(tp,0x1,1,REASON_EFFECT)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.counter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil,tp)
		or Duel.IsExistingMatchingCard(M.is,tp,0,LOCATION_GRAVE,1,nil) end
end

function s.remove(tp)
	if not Duel.IsExistingMatchingCard(s.counter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil,tp) then return 0 end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
	local tc=Duel.SelectMatchingCard(tp,s.counter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,0,1,nil,tp):GetFirst()
	if not tc then return 0 end
	local before=tc:GetCounter(0x1)
	tc:RemoveCounter(tp,0x1,math.min(10,before),REASON_EFFECT)
	return math.min(10,math.max(0,before-tc:GetCounter(0x1)))
end

function s.hypnotize(p)
	-- The stage belongs to the affected duelist, even if the generated Trap leaves the GY.
	if Duel.GetFlagEffect(p,id)==0 then Duel.RegisterFlagEffect(p,id,0,0,1,0) end
	Duel.SetFlagEffectLabel(p,id,math.min(3,Duel.GetFlagEffectLabel(p,id)+1))
	if not Duel.IsExistingMatchingCard(Card.IsCode,p,LOCATION_GRAVE,0,1,nil,199631) then
		M.create(p,LOCATION_GRAVE,1,199631)
	end
end

function s.female(tc,e)
	return not tc:IsType(TYPE_TOKEN) and not tc:IsCode(179813) and not tc:IsLocation(LOCATION_FZONE)
		and Era.IsFemale(tc) and not tc:IsImmuneToEffect(e)
end

function s.convert(tc,tp)
	local code,owner=Era.OriginCode(tc),Era.OriginOwner(tc)
	-- A card already in an ordinary S/T slot stays in that slot.
	if tc:IsLocation(LOCATION_SZONE) and not tc:IsLocation(LOCATION_PZONE) then
		if tc:IsFacedown() and Duel.ChangePosition(tc,POS_FACEUP)==0 then return false end
	elseif not Duel.MoveToField(tc,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then return false end
	local reset=RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET
	tc:ReplaceEffect(179813,reset)
	local name=Effect.CreateEffect(tc)
	name:SetType(EFFECT_TYPE_SINGLE)
	name:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	name:SetCode(EFFECT_CHANGE_CODE)
	name:SetValue(179813)
	name:SetReset(reset)
	tc:RegisterEffect(name,true)
	local kind=name:Clone()
	kind:SetCode(EFFECT_CHANGE_TYPE)
	kind:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
	tc:RegisterEffect(kind,true)
	local touch=Effect.CreateEffect(tc)
	touch:SetType(EFFECT_TYPE_SINGLE)
	touch:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	touch:SetRange(LOCATION_SZONE)
	touch:SetReset(reset)
	Era.ContinuousTouch(tc,touch)
	if Era.OriginCode(tc)~=code or Era.OriginOwner(tc)~=owner then Era.SetOrigin(tc,code,owner,reset) end
	return true
end

function s.resolve(e,tp)
	local p=1-tp
	-- The executable ERB checks the MC category without a Spell type restriction.
	local n=s.remove(tp)+Duel.GetMatchingGroupCount(M.is,tp,0,LOCATION_GRAVE,nil)
	if n==0 then return end
	M.create(p,LOCATION_DECK,math.min(10,n),M.standard)
	if n<3 then return end
	Duel.Draw(tp,1,REASON_EFFECT)
	Duel.Draw(p,1,REASON_EFFECT)
	if n>=5 and Era.IsFemaleOpponentDuelist(tp) then s.hypnotize(p) end
	if n<10 then return end
	local loc=LOCATION_HAND+LOCATION_ONFIELD+LOCATION_GRAVE
	local converted={}
	local valid=aux.NecroValleyFilter(s.female)
	for i=1,5 do
		if Duel.GetLocationCount(p,LOCATION_SZONE)<=0
			or not Duel.IsExistingMatchingCard(valid,tp,0,loc,1,nil,e) then break end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
		local tc=Duel.SelectMatchingCard(tp,valid,tp,0,loc,0,1,nil,e):GetFirst()
		if not tc then break end
		if s.convert(tc,tp) then converted[#converted+1]=tc end
	end
	local gender=EraGenderTable and EraGenderTable[Era.DuelistCode(tp)]
	local paired=gender==ERA_GENDER_MALE or gender==ERA_GENDER_FUTANARI
	-- Option A (99631 ERB L301-336): pass total converted count in counters for single vs multi opening,
	-- and frame bit 0 (skipOpening) on targets 2..N so the group opening prints once.
	for i,tc in ipairs(converted) do
		local frame=i>1 and 1 or 0
		Era.Trigger(e:GetHandler(),paired and "convert" or "convert_solo",tc,#converted,nil,tp,frame)
	end
end
