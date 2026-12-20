--39599 外導サイエンティスト (Outsider Scientist)
local s,id=GetID()
function s.initial_effect(c)
	--① Main Phase (Hand/GY): banish self, pay 1000 LP -> add 1 "Parasite" monster or 1 female Fairy/Spellcaster/Winged Beast/Beast monster from Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	e1:SetCountLimit(1,id)
	e1:SetCost(s.thcost)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	--② If banished: immediately (if you have a "Parasite" card on field/GY) or during End Phase, shuffle banished self to Set 1 "Parasite" Trap OR add banished self to hand; if no "Parasite" monster on field/GY, lose 1000 LP
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_TOHAND+CATEGORY_DAMAGE)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_REMOVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetOperation(s.rmop)
	c:RegisterEffect(e2)
end

function s.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToRemoveAsCost() and Duel.CheckLPCost(tp,1000) end
	Duel.PayLPCost(tp,1000)
	Duel.Remove(c,POS_FACEUP,REASON_COST)
end
function s.thfilter(c)
	if not (c:IsType(TYPE_MONSTER) and c:IsAbleToHand()) then return false end
	if c:IsSetCard(SET_PARASITE) then return true end
	return Era.IsFemale(c) and c:IsRace(RACE_FAIRY+RACE_SPELLCASTER+RACE_WINDBEAST+RACE_BEAST)
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end

function s.parafilter(c)
	return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsSetCard(SET_PARASITE)
end
function s.paramonfilter(c)
	return s.parafilter(c) and c:IsType(TYPE_MONSTER)
end
function s.setfilter(c)
	return c:IsSetCard(SET_PARASITE) and c:IsType(TYPE_TRAP) and c:IsSSetable()
end
function s.selffilter(c)
	return c:IsFaceup() and c:IsCode(id)
end
function s.apply_rm(e,tp)
	local g=Duel.GetMatchingGroup(s.selffilter,tp,LOCATION_REMOVED,0,nil)
	if #g==0 then return end
	local canSet=Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and g:IsExists(Card.IsAbleToDeck,1,nil)
		and Duel.IsExistingMatchingCard(s.setfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil)
	local canHand=g:IsExists(Card.IsAbleToHand,1,nil)
	if not canSet and not canHand then return end
	local op=0
	if canSet and canHand then
		op=Duel.SelectOption(tp,aux.Stringid(id,2),aux.Stringid(id,3))
	elseif canSet then
		op=0
	else
		op=1
	end
	if op==0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local sc=g:FilterSelect(tp,Card.IsAbleToDeck,1,1,nil)
		if Duel.SendtoDeck(sc,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
			local tg=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.setfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
			if #tg>0 then Duel.SSet(tp,tg) end
		end
	else
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local sc=g:FilterSelect(tp,Card.IsAbleToHand,1,1,nil)
		Duel.SendtoHand(sc,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,sc)
	end
	if not Duel.IsExistingMatchingCard(s.paramonfilter,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,1,nil) then
		Duel.SetLP(tp,math.max(0,Duel.GetLP(tp)-1000))
	end
end
function s.rmop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.IsExistingMatchingCard(s.parafilter,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,4)) then
		s.apply_rm(e,tp)
	else
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		e1:SetCode(EVENT_PHASE+PHASE_END)
		e1:SetCountLimit(1)
		e1:SetOperation(function(eff,p) s.apply_rm(eff,p) end)
		e1:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(e1,tp)
	end
end
