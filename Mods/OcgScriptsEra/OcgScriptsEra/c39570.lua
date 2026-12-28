--モイスチャー・ホール－カズーラ (Moisture Hole - Nepenthes)
local s,id=GetID()
function s.initial_effect(c)
	--① On NS/SS: SS 1 "Traptrix" monster from Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e1b)
	--② Main Phase: discard 1; send 1 "Traptrix" card from Deck to GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+200000000)
	e2:SetCost(s.tgcost)
	e2:SetTarget(s.tgtg)
	e2:SetOperation(s.tgop)
	c:RegisterEffect(e2)
	--③ Trap immunity
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCode(EFFECT_IMMUNE_EFFECT)
	e3:SetValue(s.efilter)
	c:RegisterEffect(e3)
	--S&T Zone Hole effects (59813 Pinguicula / 59812 Rafflesia / End Phase milk -> 99823)
	s.register_hole_effects(c)
end
function s.efilter(e,te)
	return te:IsActiveType(TYPE_TRAP)
end
function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_TRAPTRIX) and c:IsType(TYPE_MONSTER) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
	if #g>0 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP) end
end
function s.tgcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,nil) end
	Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD)
end
function s.tgfilter(c)
	return c:IsSetCard(SET_TRAPTRIX) and c:IsAbleToGrave()
end
function s.tgtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.tgfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
end
function s.tgop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.tgfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then Duel.SendtoGrave(g,REASON_EFFECT) end
end
function s.raf_filter(tc,tp)
	return tc:IsSummonPlayer(1-tp) and tc:IsLocation(LOCATION_MZONE)
end
function s.register_hole_effects(c)
	--Pinguicula (59813) GY effect: on opp attack, send self to GY; 0 ATK, no pos change, negate
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(id,3))
	e4:SetCategory(CATEGORY_ATKCHANGE+CATEGORY_DISABLE)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e4:SetCode(EVENT_ATTACK_ANNOUNCE)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCondition(function(e,tp)
		local hc=e:GetHandler()
		local at=Duel.GetAttacker()
		return hc:IsFaceup() and at and at:IsControler(1-tp)
			and Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_GRAVE,0,1,nil,59813)
	end)
	e4:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return e:GetHandler():IsAbleToGraveAsCost() end
		Duel.SendtoGrave(e:GetHandler(),REASON_COST)
	end)
	e4:SetOperation(function(e,tp)
		local at=Duel.GetAttacker()
		if at and at:IsRelateToBattle() and at:IsFaceup() then
			local hc=e:GetHandler()
			local ea=Effect.CreateEffect(hc)
			ea:SetType(EFFECT_TYPE_SINGLE)
			ea:SetCode(EFFECT_SET_ATTACK_FINAL)
			ea:SetValue(0)
			ea:SetReset(RESET_EVENT+RESETS_STANDARD)
			at:RegisterEffect(ea)
			local ep=Effect.CreateEffect(hc)
			ep:SetType(EFFECT_TYPE_SINGLE)
			ep:SetCode(EFFECT_CANNOT_CHANGE_POSITION)
			ep:SetReset(RESET_EVENT+RESETS_STANDARD)
			at:RegisterEffect(ep)
			local ed=Effect.CreateEffect(hc)
			ed:SetType(EFFECT_TYPE_SINGLE)
			ed:SetCode(EFFECT_DISABLE)
			ed:SetReset(RESET_EVENT+RESETS_STANDARD)
			at:RegisterEffect(ed)
			local ed2=Effect.CreateEffect(hc)
			ed2:SetType(EFFECT_TYPE_SINGLE)
			ed2:SetCode(EFFECT_DISABLE_EFFECT)
			ed2:SetReset(RESET_EVENT+RESETS_STANDARD)
			at:RegisterEffect(ed2)
		end
	end)
	c:RegisterEffect(e4)
	--Rafflesia (59812) GY effect: on opp NS/SS, destroy self and summoned monster(s) + predation
	local e5=Effect.CreateEffect(c)
	e5:SetDescription(aux.Stringid(id,4))
	e5:SetCategory(CATEGORY_DESTROY)
	e5:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e5:SetProperty(EFFECT_FLAG_DELAY)
	e5:SetCode(EVENT_SUMMON_SUCCESS)
	e5:SetRange(LOCATION_SZONE)
	e5:SetCondition(function(e,tp,eg)
		return e:GetHandler():IsFaceup() and eg:IsExists(s.raf_filter,1,nil,tp)
			and Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_GRAVE,0,1,nil,59812)
	end)
	e5:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		local g=eg:Filter(s.raf_filter,nil,tp)
		if chk==0 then return #g>0 end
		g:AddCard(e:GetHandler())
		Duel.SetTargetCard(eg)
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,#g,0,0)
	end)
	e5:SetOperation(function(e,tp,eg)
		local hc=e:GetHandler()
		if not hc:IsRelateToEffect(e) then return end
		local g=eg:Filter(function(tc) return s.raf_filter(tc,tp) and tc:IsRelateToEffect(e) end,nil)
		for tc in aux.Next(g) do
			if Era.IsFemale(tc) then Era.Trigger(hc,"predation",tc,0,hc,tp) end
		end
		g:AddCard(hc)
		Duel.Destroy(g,REASON_EFFECT)
	end)
	c:RegisterEffect(e5)
	local e5b=e5:Clone()
	e5b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e5b)
	--End Phase reaction: milk master and generate 99823 in GY
	local e6=Effect.CreateEffect(c)
	e6:SetDescription(aux.Stringid(id,5))
	e6:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e6:SetCode(EVENT_PHASE+PHASE_END)
	e6:SetRange(LOCATION_SZONE)
	e6:SetCountLimit(1)
	e6:SetCondition(function(e,tp)
		return e:GetHandler():IsFaceup() and Duel.GetTurnPlayer()==tp
	end)
	e6:SetOperation(function(e,tp)
		local hc=e:GetHandler()
		if not hc:IsRelateToEffect(e) or not hc:IsFaceup() then return end
		Era.Trigger(hc,"hole_milk",nil,0,hc,tp)
		local honey=Duel.CreateToken(tp,99823)
		Duel.SendtoGrave(honey,REASON_EFFECT)
	end)
	c:RegisterEffect(e6)
end
