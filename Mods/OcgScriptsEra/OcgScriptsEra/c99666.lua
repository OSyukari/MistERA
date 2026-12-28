--ィークギア・スレイブチェインホール (MadMachine Slave Chain Hole)
function c99666.initial_effect(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--Activate (Continuous Trap)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--① Quick (HOPT): target 1 gendered monster on field -> +1 Aphrodisiac Counter; if >=3, negate it & +1 counter to all MadMachines you control
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(99666,0))
	e1:SetCategory(CATEGORY_COUNTER+CATEGORY_DISABLE)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCountLimit(1,99666)
	e1:SetTarget(c99666.trtg)
	e1:SetOperation(c99666.trop)
	c:RegisterEffect(e1)
	--② Start of either Battle Phase (HOPT): +1 Aphrodisiac Counter & arouse all gendered monsters on field (MadMachines can still attack)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(99666,1))
	e2:SetCategory(CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1,99666+100)
	e2:SetCondition(c99666.sprcon)
	e2:SetOperation(c99666.sprop)
	c:RegisterEffect(e2)
	--③ Your Main Phase from hand (HOPT): send self to GY -> SS 1 Female from either Deck/EX Deck to opp field negated (ignoring summoning conditions), opp takes no battle damage this turn
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_HAND)
	e3:SetCountLimit(1,99666+200)
	e3:SetCost(c99666.doncost)
	e3:SetTarget(c99666.dontg)
	e3:SetOperation(c99666.donop)
	c:RegisterEffect(e3)
	--④ Your End Phase: generate random MC Spell (79840-79848) into opponent's hand
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(99666,3))
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCountLimit(1)
	e4:SetCondition(function(e,tp) return Duel.GetTurnPlayer()==tp end)
	e4:SetOperation(function(e,tp) Era.GenerateMC(tp,e:GetHandler()) end)
	c:RegisterEffect(e4)
end
function c99666.genfilter(c)
	return c:IsFaceup() and Era.IsGendered(c)
end
function c99666.trtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and c99666.genfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(c99666.genfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	Duel.SelectTarget(tp,c99666.genfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
end
function c99666.trop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
	local doer=Era.MadMachineDoer(tp,c,tc)
	Era.AddAphrodisiacCounter(tc,c,1,doer)
	if tc:GetCounter(COUNTER_APHRODISIAC)>=3 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
		local e2=e1:Clone()
		e2:SetCode(EFFECT_DISABLE_EFFECT)
		tc:RegisterEffect(e2)
		local mg=Duel.GetMatchingGroup(function(mc) return mc:IsFaceup() and mc:IsSetCard(SET_MAD_MACHINE) end,tp,LOCATION_MZONE,0,nil)
		for mc in aux.Next(mg) do
			Era.AddAphrodisiacCounter(mc,c,1,doer)
		end
	end
	Era.Trigger(c,"trap",tc,tc:GetCounter(COUNTER_APHRODISIAC),doer)
end
function c99666.sprcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(c99666.genfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil)
end
function c99666.sprop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(c99666.genfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	local doer=Era.MadMachineDoer(tp,c,g:GetFirst())
	for tc in aux.Next(g) do
		Era.AddAphrodisiacCounter(tc,c,1,doer)
	end
	for tc in aux.Next(g) do
		Era.GrantTouch(tc,true)
		Era.SetAroused(tc,c,nil,tc:IsSetCard(SET_MAD_MACHINE),doer)
	end
	if #g>0 then
		Era.Trigger(c,"spread",g,0,doer)
		-- JP L219–299. Field statuses precede the independent captive.
		Era.MachineProduction(c,tp,"produce",doer)
	end
end
function c99666.doncost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToGraveAsCost() end
	Duel.SendtoGrave(c,REASON_COST)
end
function c99666.donfilter(c,e,tp)
	if not c:IsType(TYPE_MONSTER) or not Era.IsFemale(c) then return false end
	if c:IsLocation(LOCATION_EXTRA) then
		return Duel.GetLocationCountFromEx(1-tp,tp,nil,c)>0 and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP,1-tp)
	end
	return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP,1-tp)
end
function c99666.dontg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c99666.donfilter,tp,LOCATION_DECK+LOCATION_EXTRA,LOCATION_DECK+LOCATION_EXTRA,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,PLAYER_ALL,LOCATION_DECK+LOCATION_EXTRA)
end
function c99666.donop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_FIELD)
	e0:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e0:SetCode(EFFECT_AVOID_BATTLE_DAMAGE)
	e0:SetTargetRange(0,1)
	e0:SetValue(1)
	e0:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e0,tp)
	local g=Duel.GetMatchingGroup(c99666.donfilter,tp,LOCATION_DECK+LOCATION_EXTRA,LOCATION_DECK+LOCATION_EXTRA,nil,e,tp)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=g:Select(tp,1,1,nil):GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,tp,1-tp,true,false,POS_FACEUP) then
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
	if tc and tc:IsLocation(LOCATION_MZONE) then
		Era.GrantTouch(tc)
		Era.Trigger(c,"donate",tc,0,Era.MadMachineDoer(tp,c))
	end
end
