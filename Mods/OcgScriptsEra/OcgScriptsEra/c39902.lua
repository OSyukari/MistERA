--ィークギア・シリコンチェーンソーゴーレム (MadMachine Silicone Chainsaw Golem)
function c39902.initial_effect(c)
	Era.MachineEnd(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_ADD_SETCODE)
	e0:SetRange(LOCATION_MZONE+LOCATION_SZONE+LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_EXTRA+LOCATION_DECK)
	e0:SetValue(SET_MAD_MACHINE)
	c:RegisterEffect(e0)
	--① Hand/GY (HOPT): if opp controls a monster, banish 1 Female from either GY to SS this (store character); EX lock MadMachine
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	e1:SetCountLimit(1,39902)
	e1:SetCondition(c39902.spcon)
	e1:SetTarget(c39902.sptg)
	e1:SetOperation(c39902.spop)
	c:RegisterEffect(e1)
	--② Battle-destroy opp monster -> GY: SS it to opp field negated + 1 Aphrodisiac Counter
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_BATTLE_DESTROYING)
	e2:SetCondition(aux.bdogcon)
	e2:SetTarget(c39902.revtg)
	e2:SetOperation(c39902.revop)
	c:RegisterEffect(e2)
	--③ +500 ATK per Aphrodisiac Counter & can attack monsters up to counters + 1 times
	local e3a=Effect.CreateEffect(c)
	e3a:SetType(EFFECT_TYPE_SINGLE)
	e3a:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3a:SetCode(EFFECT_UPDATE_ATTACK)
	e3a:SetRange(LOCATION_MZONE)
	e3a:SetValue(function(e,c) return c:GetCounter(COUNTER_APHRODISIAC)*500 end)
	c:RegisterEffect(e3a)
	local e3b=Effect.CreateEffect(c)
	e3b:SetType(EFFECT_TYPE_SINGLE)
	e3b:SetCode(EFFECT_EXTRA_ATTACK_MONSTER)
	e3b:SetValue(function(e,c) return c:GetCounter(COUNTER_APHRODISIAC) end)
	c:RegisterEffect(e3b)
	--④ OPT Main Phase: banish 1 Female from either GY -> +1 Aphrodisiac Counter on this card
	local e4=Effect.CreateEffect(c)
	e4:SetCategory(CATEGORY_COUNTER)
	e4:SetType(EFFECT_TYPE_IGNITION)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetCost(c39902.ctcost)
	e4:SetTarget(c39902.cttg)
	e4:SetOperation(c39902.ctop)
	c:RegisterEffect(e4)
end
function c39902.rmfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToRemove()
end
function c39902.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetFieldGroupCount(tp,0,LOCATION_MZONE)>0
end
function c39902.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and Duel.IsExistingMatchingCard(c39902.rmfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,c) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,PLAYER_ALL,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39902.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.RestrictExtraToMadMachine(c,tp)
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39902.rmfilter),tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,c)
	local rc=g:GetFirst()
	if not rc then return end
	local rcode,rowner=Era.OriginCode(rc),Era.OriginOwner(rc)
	if Duel.Remove(rc,POS_FACEUP,REASON_EFFECT)>0 and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.SetStoredCharacter(c,c,rcode,rowner)
		Era.Trigger(c,"call",rc,0,c)
	end
end
function c39902.revtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local bc=e:GetHandler():GetBattleTarget()
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and bc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,1-tp) end
	Duel.SetTargetCard(bc)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,bc,1,0,0)
end
function c39902.revop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or Duel.GetLocationCount(1-tp,LOCATION_MZONE)<=0 then return end
	if Duel.SpecialSummonStep(tc,0,tp,1-tp,false,false,POS_FACEUP) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
		local e2=e1:Clone()
		e2:SetCode(EFFECT_DISABLE_EFFECT)
		tc:RegisterEffect(e2)
	end
	Duel.SpecialSummonComplete()
	if tc:IsLocation(LOCATION_MZONE) then
		Era.AddAphrodisiacCounter(tc,c,1,c)
		Era.Trigger(c,"revive",tc,tc:GetCounter(COUNTER_APHRODISIAC),c)
	end
end
function c39902.ctcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39902.rmfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,c39902.rmfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil)
	Duel.Remove(g,POS_FACEUP,REASON_COST)
end
function c39902.cttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsCanAddCounter(COUNTER_APHRODISIAC,1) end
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,e:GetHandler(),1,0,COUNTER_APHRODISIAC)
end
function c39902.ctop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddAphrodisiacCounter(c,c,1,c)
	end
end
