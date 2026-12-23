--ィークギア・スレイヴプレイハウスフィールド (MadMachine Slave Playhouse Field)
function c39913.initial_effect(c)
	c:EnableReviveLimit()
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	aux.AddFusionProcMix(c,true,true,c39913.mat1,c39913.mat2,c39913.mat2)
	--Alt Extra Deck Summon: shuffle 1 MadMachine monster + 2 Female monsters from either GY/Banished into Deck
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_TODECK+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetTarget(c39913.exstg)
	e0:SetOperation(c39913.exsop)
	c:RegisterEffect(e0)
	--① On Special Summon (HOPT): place 1 MadMachine Continuous S/T from Deck face-up in S/T Zone
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,39913)
	e1:SetTarget(c39913.pltg)
	e1:SetOperation(c39913.plop)
	c:RegisterEffect(e1)
	--② Your Main Phase (HOPT): if opp LP <= 1000 and opp is a valid duelist, summon opp duelist to opp field (0/0, negated, non-material, aroused)
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOKEN)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,39913+100)
	e2:SetCondition(c39913.avcon)
	e2:SetTarget(c39913.avtg)
	e2:SetOperation(c39913.avop)
	c:RegisterEffect(e2)
	--③ Mandatory on opp attack declaration: +1 Aphrodisiac Counter on attacker; if >=3, negate the attack
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_COUNTER)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_ATTACK_ANNOUNCE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCondition(function(e,tp) return Duel.GetAttacker():IsControler(1-tp) end)
	e3:SetOperation(c39913.atkop)
	c:RegisterEffect(e3)
	--④ While you control a MadMachine monster with >=5000 ATK, your face-up MadMachine S/T cards cannot be destroyed
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e4:SetRange(LOCATION_MZONE)
	e4:SetTargetRange(LOCATION_SZONE,0)
	e4:SetCondition(c39913.indcon)
	e4:SetTarget(function(e,tc) return tc:IsFaceup() and tc:IsSetCard(SET_MAD_MACHINE) end)
	e4:SetValue(1)
	c:RegisterEffect(e4)
end
function c39913.mat1(c)
	return c:IsSetCard(SET_MAD_MACHINE)
end
function c39913.mat2(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c39913.td1(c,tp)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:IsAbleToDeck()
		and Duel.IsExistingMatchingCard(c39913.td2,tp,LOCATION_GRAVE+LOCATION_REMOVED,LOCATION_GRAVE+LOCATION_REMOVED,2,c)
end
function c39913.td2(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToDeck()
end
function c39913.exstg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false)
		and Duel.IsExistingMatchingCard(c39913.td1,tp,LOCATION_GRAVE+LOCATION_REMOVED,LOCATION_GRAVE+LOCATION_REMOVED,1,nil,tp) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,3,PLAYER_ALL,LOCATION_GRAVE+LOCATION_REMOVED)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39913.exsop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCountFromEx(tp,tp,nil,c)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g1=Duel.SelectMatchingCard(tp,c39913.td1,tp,LOCATION_GRAVE+LOCATION_REMOVED,LOCATION_GRAVE+LOCATION_REMOVED,1,1,nil,tp)
	local tc=g1:GetFirst()
	if not tc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g2=Duel.SelectMatchingCard(tp,c39913.td2,tp,LOCATION_GRAVE+LOCATION_REMOVED,LOCATION_GRAVE+LOCATION_REMOVED,2,2,tc)
	if #g2<2 then return end
	g1:Merge(g2)
	if Duel.SendtoDeck(g1,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==3 then
		if Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)>0 then
			c:CompleteProcedure()
			if tc:GetFlagEffect(ERA_FLAG_ORIGIN_CODE)>0 then Era.MachineIntake(c,tc) end
		end
	end
end
function c39913.plfilter(c,tp)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_CONTINUOUS) and c:IsType(TYPE_SPELL+TYPE_TRAP)
		and not c:IsForbidden()
end
function c39913.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(c39913.plfilter,tp,LOCATION_DECK,0,1,nil,tp) end
end
function c39913.plop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g=Duel.SelectMatchingCard(tp,c39913.plfilter,tp,LOCATION_DECK,0,1,1,nil,tp)
	local tc=g:GetFirst()
	if tc then
		-- JP L256–321. Only successful placement starts production, never the avatar effect.
		if Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
			Era.MachineProduction(e:GetHandler(),tp,"produce")
		end
	end
end
function c39913.avcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetLP(1-tp)<=1000 and Era.DuelistCode(1-tp)>0
end
function c39913.avtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,0)
end
function c39913.avop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(1-tp,LOCATION_MZONE)<=0 then return end
	local code=Era.DuelistCode(1-tp)
	if code<=0 then return end
	local av=Duel.CreateToken(1-tp,code)
	if av and Duel.SpecialSummonStep(av,0,tp,1-tp,true,false,POS_FACEUP) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_SET_ATTACK_FINAL)
		e1:SetValue(0)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		av:RegisterEffect(e1)
		local e2=e1:Clone()
		e2:SetCode(EFFECT_SET_DEFENSE_FINAL)
		av:RegisterEffect(e2)
		local e3=e1:Clone()
		e3:SetCode(EFFECT_DISABLE)
		av:RegisterEffect(e3)
		local e4=e1:Clone()
		e4:SetCode(EFFECT_DISABLE_EFFECT)
		av:RegisterEffect(e4)
		Era.CannotBeMaterial(av,c)
	end
	Duel.SpecialSummonComplete()
	if av and av:IsLocation(LOCATION_MZONE) then
		Era.GrantTouch(av)
		Era.SetStatus(av,ERA_FLAG_NAKED)
		local host=Era.MachineHost(c) or c
		Era.SetAroused(av,c,nil,false,host)
		Era.Trigger(c,"avatar",av,0,host)
	end
end
function c39913.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local a=Duel.GetAttacker()
	if not a or not a:IsRelateToBattle() or not a:IsFaceup() then return end
	Era.AddAphrodisiacCounter(a,c,1,c)
	if a:GetCounter(COUNTER_APHRODISIAC)>=3 then
		Duel.NegateAttack()
		Era.Trigger(c,"intercept",a,a:GetCounter(COUNTER_APHRODISIAC),c)
	end
end
function c39913.indcon(e)
	return Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_MAD_MACHINE) and tc:IsAttackAbove(5000) end,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end
