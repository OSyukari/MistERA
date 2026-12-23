--ィークギア・ドラッグプラントボックス (MadMachine Drug Plant Box)
function c39912.initial_effect(c)
	Era.MachineEnd(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--① From hand (HOPT): if you control a MadMachine card, send 1 Female from your Hand/Deck or opp Deck to GY -> SS self, arouse all gendered monsters on field + 1 Aphrodisiac Counter each (aroused MadMachines can still attack)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON+CATEGORY_COUNTER)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,39912)
	e1:SetCondition(c39912.spcon)
	e1:SetTarget(c39912.sptg)
	e1:SetOperation(c39912.spop)
	c:RegisterEffect(e1)
	--② Quick Main Phase (HOPT): +1 Aphrodisiac Counter on self; if >=3, remove all and draw 1
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_COUNTER+CATEGORY_DRAW)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMING_MAIN_END)
	e2:SetCountLimit(1,39912+100)
	e2:SetCondition(c39912.cyccon)
	e2:SetTarget(c39912.cyctg)
	e2:SetOperation(c39912.cycop)
	c:RegisterEffect(e2)
	--③ Mandatory: when opp Normal/Special Summons a Female monster, arouse it + 1 Aphrodisiac Counter
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_COUNTER)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_SUMMON_SUCCESS)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCondition(c39912.sprcon)
	e3:SetOperation(c39912.sprop)
	c:RegisterEffect(e3)
	local e3b=e3:Clone()
	e3b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e3b)
end
function c39912.mmfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_MAD_MACHINE)
end
function c39912.tgfem(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToGrave()
end
function c39912.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(c39912.mmfilter,tp,LOCATION_ONFIELD,0,1,nil)
end
function c39912.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and (Duel.IsExistingMatchingCard(c39912.tgfem,tp,LOCATION_HAND+LOCATION_DECK,0,1,c)
			or Duel.IsExistingMatchingCard(c39912.tgfem,tp,0,LOCATION_DECK,1,nil)) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,PLAYER_ALL,LOCATION_HAND+LOCATION_DECK)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39912.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(c39912.tgfem,tp,LOCATION_HAND+LOCATION_DECK,0,c)
	g:Merge(Duel.GetMatchingGroup(c39912.tgfem,tp,0,LOCATION_DECK,nil))
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local rc=g:Select(tp,1,1,nil):GetFirst()
	if rc and Duel.SendtoGrave(rc,REASON_EFFECT)>0 and c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		if Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0 then
			Era.MachineIntake(c,rc)
			Era.Trigger(c,"infect",rc,0,c)
			local fg=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and Era.IsGendered(tc) end,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
			for tc in aux.Next(fg) do
				Era.AddAphrodisiacCounter(tc,c,1,c)
			end
			for tc in aux.Next(fg) do
				Era.GrantTouch(tc,true)
				Era.SetAroused(tc,c,nil,tc:IsSetCard(SET_MAD_MACHINE),c)
			end
		end
	end
end
function c39912.cyccon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return ph==PHASE_MAIN1 or ph==PHASE_MAIN2
end
function c39912.cyctg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsCanAddCounter(COUNTER_APHRODISIAC,1) end
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,e:GetHandler(),1,0,COUNTER_APHRODISIAC)
end
function c39912.cycop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	Era.AddAphrodisiacCounter(c,c,1,c)
	local host=Era.MachineHost(c)
	if host then Era.Trigger(c,"cycle",host,c:GetCounter(COUNTER_APHRODISIAC),c) end
	local ct=c:GetCounter(COUNTER_APHRODISIAC)
	if ct>=3 and c:RemoveCounter(tp,COUNTER_APHRODISIAC,ct,REASON_EFFECT) then
		-- JP L475–534. A second body supplies the three laser rounds. No candidate
		-- suppresses only the scene, preserving the existing counter payment and draw.
		if host then Era.MachineProduction(c,tp,"refine") end
		Duel.Draw(tp,1,REASON_EFFECT)
	end
end
function c39912.sprfilter(c,tp)
	return c:IsFaceup() and c:IsControler(1-tp) and Era.IsFemale(c)
end
function c39912.sprcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(c39912.sprfilter,1,nil,tp)
end
function c39912.sprop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=eg:Filter(c39912.sprfilter,nil,tp)
	for tc in aux.Next(g) do
		Era.Trigger(c,"spread",tc,tc:GetCounter(COUNTER_APHRODISIAC),c)
		Era.SetAroused(tc,c,nil,false,c)
		Era.AddAphrodisiacCounter(tc,c,1,c)
	end
end
