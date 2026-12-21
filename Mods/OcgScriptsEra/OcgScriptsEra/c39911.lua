--ィークギア・スプレンドバトラーノイド (MadMachine Splend Butlernoid)
function c39911.initial_effect(c)
	c:EnableReviveLimit()
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	aux.AddFusionProcMix(c,true,true,c39911.mat1,c39911.mat2,c39911.mat2)
	--Alt Extra Deck Summon (HOPT): Tribute 1 Lv>=6 MadMachine + 2 Female Machines you control
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_RELEASE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCountLimit(1,39911)
	e0:SetTarget(c39911.exstg)
	e0:SetOperation(c39911.exsop)
	c:RegisterEffect(e0)
	--① Quick Main Phase (HOPT): +1 Aphrodisiac Counter to 1 monster on field; if >=3, place in S/T Zone as 139911 Punishment Cross
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_COUNTER)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_MZONE)
	e1:SetHintTiming(0,TIMING_MAIN_END)
	e1:SetCountLimit(1,39911+100)
	e1:SetCondition(c39911.ctcon)
	e1:SetTarget(c39911.cttg)
	e1:SetOperation(c39911.ctop)
	c:RegisterEffect(e1)
	--② When opp Special Summons a gendered monster (HOPT): negate its effects, +1 Aphrodisiac Counter, non-material this turn
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_DISABLE+CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,39911+200)
	e2:SetCondition(c39911.bindcon)
	e2:SetTarget(c39911.bindtg)
	e2:SetOperation(c39911.bindop)
	c:RegisterEffect(e2)
	--③ Either End Phase (HOPT): send 1 Punishment Cross (139911) from either S/T Zone to GY -> SS 1 MadMachine from Deck/Hand/GY, inherits its character
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,39911+300)
	e3:SetCost(c39911.relcost)
	e3:SetTarget(c39911.reltg)
	e3:SetOperation(c39911.relop)
	c:RegisterEffect(e3)
end
function c39911.mat1(c)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsLevelAbove(6)
end
function c39911.mat2(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c39911.rel1(c,tp)
	return c:IsFaceup() and c:IsSetCard(SET_MAD_MACHINE) and c:IsLevelAbove(6) and c:IsReleasableByEffect()
		and Duel.IsExistingMatchingCard(c39911.rel2,tp,LOCATION_MZONE,0,2,c)
end
function c39911.rel2(c)
	return c:IsFaceup() and c:IsRace(RACE_MACHINE) and Era.IsFemale(c) and c:IsReleasableByEffect()
end
function c39911.exstg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,0,tp,true,false)
		and Duel.IsExistingMatchingCard(c39911.rel1,tp,LOCATION_MZONE,0,1,nil,tp) end
	Duel.SetOperationInfo(0,CATEGORY_RELEASE,nil,3,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39911.exsop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g1=Duel.SelectMatchingCard(tp,c39911.rel1,tp,LOCATION_MZONE,0,1,1,nil,tp)
	local tc=g1:GetFirst()
	if not tc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g2=Duel.SelectMatchingCard(tp,c39911.rel2,tp,LOCATION_MZONE,0,2,2,tc)
	if #g2<2 then return end
	g1:Merge(g2)
	if Duel.Release(g1,REASON_EFFECT)==3 and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0 then
		if Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)>0 then
			c:CompleteProcedure()
			if tc:GetFlagEffect(ERA_FLAG_ORIGIN_CODE)>0 then Era.MachineIntake(c,tc) end
		end
	end
end
function c39911.ctcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return ph==PHASE_MAIN1 or ph==PHASE_MAIN2
end
function c39911.cttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,nil,1,PLAYER_ALL,LOCATION_MZONE)
end
function c39911.ctop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_COUNTER)
	local g=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	local tc=g:GetFirst()
	if not tc then return end
	Era.AddAphrodisiacCounter(tc,c,1,c)
	if tc:GetCounter(COUNTER_APHRODISIAC)>=3 then
		local origCode,origOwner=Era.OriginCode(tc),Era.OriginOwner(tc)
		local destP=tc:GetControler()
		if Duel.GetLocationCount(destP,LOCATION_SZONE)<=0 then destP=1-destP end
		if Duel.GetLocationCount(destP,LOCATION_SZONE)>0 and Duel.MoveToField(tc,tp,destP,LOCATION_SZONE,POS_FACEUP,true) then
			local e1=Effect.CreateEffect(c)
			e1:SetCode(EFFECT_CHANGE_TYPE)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
			e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
			tc:RegisterEffect(e1)
			local e2=Effect.CreateEffect(c)
			e2:SetCode(EFFECT_CHANGE_CODE)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
			e2:SetValue(139911)
			tc:RegisterEffect(e2)
			tc:RegisterFlagEffect(ERA_FLAG_PUNISHMENT_CROSS,RESET_EVENT+RESETS_STANDARD,0,1)
			Era.SetOrigin(tc,origCode,origOwner)
			Era.Trigger(c,"cross",tc,tc:GetCounter(COUNTER_APHRODISIAC),c)
		end
	end
end
function c39911.bindfilter(c,tp)
	return c:IsFaceup() and c:IsControler(1-tp) and Era.IsGendered(c)
end
function c39911.bindcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(c39911.bindfilter,1,nil,tp)
end
function c39911.bindtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local g=eg:Filter(c39911.bindfilter,nil,tp)
	Duel.SetTargetCard(g)
	Duel.SetOperationInfo(0,CATEGORY_DISABLE,g,#g,0,0)
end
function c39911.bindop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetTargetsRelateToChain():Filter(c39911.bindfilter,nil,tp)
	for tc in aux.Next(g) do
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
		local e2=e1:Clone()
		e2:SetCode(EFFECT_DISABLE_EFFECT)
		tc:RegisterEffect(e2)
		Era.CannotBeMaterial(tc,c,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		Era.SetStatus(tc,ERA_FLAG_RESTRAINED,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		Era.AddAphrodisiacCounter(tc,c,1,c)
		Era.Trigger(c,"bind",tc,tc:GetCounter(COUNTER_APHRODISIAC),c)
	end
end
function c39911.crossfilter(c)
	return c:IsFaceup() and (c:IsCode(139911) or c:GetFlagEffect(ERA_FLAG_PUNISHMENT_CROSS)>0) and c:IsAbleToGraveAsCost()
end
function c39911.relcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39911.crossfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,c39911.crossfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil)
	local tc=g:GetFirst()
	e:SetLabel(Era.OriginCode(tc),Era.OriginOwner(tc))
	Duel.SendtoGrave(tc,REASON_COST)
end
function c39911.spfilter(c,e,tp)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39911.reltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39911.spfilter,tp,LOCATION_DECK+LOCATION_HAND+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK+LOCATION_HAND+LOCATION_GRAVE)
end
function c39911.relop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local origCode,origOwner=e:GetLabel()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39911.spfilter),tp,LOCATION_DECK+LOCATION_HAND+LOCATION_GRAVE,0,1,1,nil,e,tp)
	local tc=g:GetFirst()
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		if origCode and origCode>0 then
			local e0=Effect.CreateEffect(c)
			e0:SetType(EFFECT_TYPE_SINGLE)
			e0:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
			e0:SetCode(EFFECT_ADD_SETCODE)
			e0:SetRange(LOCATION_MZONE+LOCATION_SZONE+LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_EXTRA+LOCATION_DECK)
			e0:SetValue(SET_MAD_MACHINE)
			e0:SetReset(0)
			tc:RegisterEffect(e0,true)
			Era.SetStoredCharacter(tc,c,origCode,origOwner)
			Era.MachineIntake(tc,tc)
		end
		Era.Trigger(c,"release",tc,0,c)
	end
end
