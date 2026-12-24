-- Lewd Abyss Script - Abyss Harem (79808)
local s,id=GetID()
local SET_ERA_ABYSSACTOR=SET_ERA_ABYSSACTOR or 0xe70
function s.initial_effect(c)
	-- ① Control 2+ Female EraAbyssActor monsters: negate up to that many face-up opponent cards
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DISABLE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.con1)
	e1:SetTarget(s.tg1)
	e1:SetOperation(s.op1)
	c:RegisterEffect(e1)
	-- ② Destroyed by opponent's card effect while an EraAbyssActor card is on either field: add 2 Female monsters with different names from Deck
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_DESTROYED)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.con2)
	e2:SetTarget(s.tg2)
	e2:SetOperation(s.op2)
	c:RegisterEffect(e2)
end
function s.generateFilm(tp,actress)
	if not actress then return end
	if not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79805) end,tp,LOCATION_FZONE,0,1,nil) then return end
	if Duel.GetLocationCount(1-tp,LOCATION_SZONE)<=0 then return end
	local film=Duel.CreateToken(1-tp,179805)
	if Duel.MoveToField(film,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then
		local code=actress:GetCode()
		film:RegisterFlagEffect(179805,RESET_EVENT+RESETS_STANDARD,0,1,code)
		Duel.Hint(HINT_CODE,tp,code)
	end
end
function s.femactor(c)
	return c:IsFaceup() and c:IsSetCard(SET_ERA_ABYSSACTOR) and Era.IsFemale(c)
end
function s.con1(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.femactor,tp,LOCATION_MZONE,0,2,nil)
end
function s.negfilter(c)
	return c:IsFaceup() and aux.NegateAnyFilter(c)
end
function s.tg1(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.negfilter,tp,0,LOCATION_ONFIELD,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_DISABLE,nil,1,1-tp,LOCATION_ONFIELD)
end
function s.op1(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ct=Duel.GetMatchingGroupCount(s.femactor,tp,LOCATION_MZONE,0,nil)
	if ct<=0 then return end
	local g=Duel.GetMatchingGroup(s.negfilter,tp,0,LOCATION_ONFIELD,nil)
	if #g>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISABLE)
		local sg=g:Select(tp,1,math.min(ct,#g),nil)
		for tc in aux.Next(sg) do
			Duel.NegateRelatedChain(tc,RESET_TURN_SET)
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			e2:SetValue(RESET_TURN_SET)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e2)
			if tc:IsType(TYPE_TRAPMONSTER) then
				local e3=Effect.CreateEffect(c)
				e3:SetType(EFFECT_TYPE_SINGLE)
				e3:SetCode(EFFECT_DISABLE_TRAPMONSTER)
				e3:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e3)
			end
		end
	end
	local actresses=Duel.GetMatchingGroup(s.femactor,tp,LOCATION_MZONE,0,nil)
	if #actresses>0 then
		Era.Trigger(c,"harem",actresses,500,actresses:GetFirst(),tp)
		s.generateFilm(tp,actresses:GetFirst())
	end
end
function s.actorfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_ERA_ABYSSACTOR)
end
function s.con2(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsReason(REASON_EFFECT) and rp==1-tp
		and Duel.IsExistingMatchingCard(s.actorfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
end
function s.thfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToHand()
end
function s.tg2(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local g=Duel.GetMatchingGroup(s.thfilter,tp,LOCATION_DECK,0,nil)
		return g:GetClassCount(Card.GetCode)>=2
	end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,2,tp,LOCATION_DECK)
end
function s.op2(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(s.thfilter,tp,LOCATION_DECK,0,nil)
	if g:GetClassCount(Card.GetCode)<2 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local sg=g:SelectSubGroup(tp,aux.dncheck,false,2,2)
	if sg and #sg==2 and Duel.SendtoHand(sg,nil,REASON_EFFECT)==2 then
		Duel.ConfirmCards(1-tp,sg)
		local a1=sg:GetFirst()
		local a2=sg:GetNext()
		if a1 and a2 then
			-- Pass actress1 as doer (duelSource) and actress2 as target (duelTargets) for 3P with duelOwner
			Era.Trigger(e:GetHandler(),"harem_destroy",a2,500,a1,tp)
			s.generateFilm(tp,a1)
		end
	end
end
