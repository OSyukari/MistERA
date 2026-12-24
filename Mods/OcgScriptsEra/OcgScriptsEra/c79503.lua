--御巫舞踊－豊穣舞 (Mikanko Dance - Harvest Dance)
--JP 79503_御巫舞踊－豊穣舞.ERB
local s,id=GetID()

function s.initial_effect(c)
	--① Quick-Play (HOPT): arouse opponent's gendered monsters, -800 ATK per Mikanko, gain 800 LP per Female on field, steal <=800 ATK Female monsters as Mikanko
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_ATKCHANGE+CATEGORY_RECOVER+CATEGORY_CONTROL)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.actcon)
	e1:SetTarget(s.acttg)
	e1:SetOperation(s.actop)
	c:RegisterEffect(e1)
	--② GY Ignition (HOPT): banish self; add 1 "Mikanko" Ritual Spell from Deck or Banished to hand
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end

function s.mikankofilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_MIKANKO)
end
function s.femmikankofilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_MIKANKO) and Era.IsFemale(c)
end
function s.genderedfilter(c)
	return c:IsFaceup() and Era.IsGendered(c)
end
function s.femfilter(c)
	return c:IsFaceup() and Era.IsFemale(c)
end
function s.stealfilter(c)
	return c:IsFaceup() and Era.IsFemale(c) and c:IsAttackBelow(800) and c:IsControlerCanBeChanged()
end

function s.actcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.mikankofilter,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(s.genderedfilter,tp,0,LOCATION_MZONE,1,nil)
end
function s.acttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local fcount=Duel.GetMatchingGroupCount(s.femfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	if fcount>0 then
		Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,fcount*800)
	end
end
function s.actop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local dancer=Duel.GetFirstMatchingCard(s.femmikankofilter,tp,LOCATION_MZONE,0,nil)
	if dancer then
		Era.Trigger(c,"harvest",dancer,0,nil,tp)
	end
	local og=Duel.GetMatchingGroup(s.genderedfilter,tp,0,LOCATION_MZONE,nil)
	local mcount=Duel.GetMatchingGroupCount(s.mikankofilter,tp,LOCATION_MZONE,0,nil)
	for tc in aux.Next(og) do
		Era.SetAroused(tc,c,nil,false,c)
		if mcount>0 then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_UPDATE_ATTACK)
			e1:SetValue(-800*mcount)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
		end
	end
	local fcount=Duel.GetMatchingGroupCount(s.femfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	if fcount>0 then
		Duel.Recover(tp,800*fcount,REASON_EFFECT)
	end
	Duel.AdjustAll()
	local ft=Duel.GetLocationCount(tp,LOCATION_MZONE)
	if ft<=0 then return end
	local sg=Duel.GetMatchingGroup(s.stealfilter,tp,0,LOCATION_MZONE,nil)
	if #sg==0 then return end
	if #sg>ft then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
		sg=sg:Select(tp,ft,ft,nil)
	end
	if Duel.GetControl(sg,tp)>0 then
		for tc in aux.Next(sg) do
			if tc:IsControler(tp) and tc:IsFaceup() then
				local e2=Effect.CreateEffect(c)
				e2:SetType(EFFECT_TYPE_SINGLE)
				e2:SetCode(EFFECT_ADD_SETCODE)
				e2:SetValue(SET_MIKANKO)
				e2:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e2)
			end
		end
	end
end

function s.ritspellfilter(c)
	return (c:IsCode(16310544,79504) or (c:IsSetCard(SET_MIKANKO) and c:IsType(TYPE_RITUAL) and c:IsType(TYPE_SPELL)))
		and (c:IsLocation(LOCATION_DECK) or c:IsFaceup())
		and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.ritspellfilter,tp,LOCATION_DECK+LOCATION_REMOVED,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_REMOVED)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.ritspellfilter,tp,LOCATION_DECK+LOCATION_REMOVED,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
