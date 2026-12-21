--ィークギア・ドリルバイブゴーレム (MadMachine Drill Vibe Golem)
function c39901.initial_effect(c)
	Era.MachineEnd(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--Keep MadMachine setcode even when storing a captured character's name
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
	e1:SetCountLimit(1,39901)
	e1:SetCondition(c39901.spcon)
	e1:SetTarget(c39901.sptg)
	e1:SetOperation(c39901.spop)
	c:RegisterEffect(e1)
	--② Battle-destroy opp monster -> GY: SS it to opp field with 0 ATK/DEF + 1 Aphrodisiac Counter
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_BATTLE_DESTROYING)
	e2:SetCondition(aux.bdogcon)
	e2:SetTarget(c39901.revtg)
	e2:SetOperation(c39901.revop)
	c:RegisterEffect(e2)
	--③ Can attack monsters up to Aphrodisiac Counters + 1 times per Battle Phase
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetCode(EFFECT_EXTRA_ATTACK_MONSTER)
	e3:SetValue(function(e,c) return c:GetCounter(COUNTER_APHRODISIAC) end)
	c:RegisterEffect(e3)
	--④ OPT Main Phase: remove all Aphrodisiac Counters -> destroy that many opp cards, then +1 counter
	local e4=Effect.CreateEffect(c)
	e4:SetCategory(CATEGORY_DESTROY+CATEGORY_COUNTER)
	e4:SetType(EFFECT_TYPE_IGNITION)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetTarget(c39901.destg)
	e4:SetOperation(c39901.desop)
	c:RegisterEffect(e4)
end
function c39901.rmfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToRemove()
end
function c39901.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetFieldGroupCount(tp,0,LOCATION_MZONE)>0
end
function c39901.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and Duel.IsExistingMatchingCard(c39901.rmfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,c) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,PLAYER_ALL,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39901.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.RestrictExtraToMadMachine(c,tp)
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39901.rmfilter),tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,c)
	local rc=g:GetFirst()
	if not rc then return end
	local rcode,rowner=Era.OriginCode(rc),Era.OriginOwner(rc)
	if Duel.Remove(rc,POS_FACEUP,REASON_EFFECT)>0 and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.SetStoredCharacter(c,c,rcode,rowner)
		Era.Trigger(c,"call",rc,0,c)
	end
end
function c39901.revtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local bc=e:GetHandler():GetBattleTarget()
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and bc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,1-tp) end
	Duel.SetTargetCard(bc)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,bc,1,0,0)
end
function c39901.revop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or Duel.GetLocationCount(1-tp,LOCATION_MZONE)<=0 then return end
	if Duel.SpecialSummon(tc,0,tp,1-tp,false,false,POS_FACEUP)>0 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_SET_ATTACK_FINAL)
		e1:SetValue(0)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
		local e2=e1:Clone()
		e2:SetCode(EFFECT_SET_DEFENSE_FINAL)
		tc:RegisterEffect(e2)
		Era.AddAphrodisiacCounter(tc,c,1,c)
		Era.Trigger(c,"revive",tc,tc:GetCounter(COUNTER_APHRODISIAC),c)
	end
end
function c39901.destg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local ct=c:GetCounter(COUNTER_APHRODISIAC)
	if chk==0 then return ct>0 or c:IsCanAddCounter(COUNTER_APHRODISIAC,1) end
	if ct>0 then
		local g=Duel.GetFieldGroup(tp,0,LOCATION_ONFIELD)
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,math.min(ct,#g),0,0)
	end
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,c,1,0,COUNTER_APHRODISIAC)
end
function c39901.desop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local ct=c:GetCounter(COUNTER_APHRODISIAC)
	if ct>0 and c:RemoveCounter(tp,COUNTER_APHRODISIAC,ct,REASON_EFFECT) then
		local og=Duel.GetFieldGroup(tp,0,LOCATION_ONFIELD)
		if #og>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
			local dg=og:Select(tp,1,math.min(ct,#og),nil)
			if #dg>0 then
				Duel.Destroy(dg,REASON_EFFECT)
				Era.Trigger(c,"discharge",dg:GetFirst(),ct,c)
			end
		end
	end
	Era.AddAphrodisiacCounter(c,c,1,c)
end
