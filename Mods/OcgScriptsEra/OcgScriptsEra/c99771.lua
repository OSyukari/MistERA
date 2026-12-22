--ドラグマーラの尋問 (Dogmarra Interrogation)
function c99771.initial_effect(c)
	--① HOPT (shared with ②): steal 1 female monster from opponent's GY into your GY (ownership rewrite), inspect opp hand; if 2+ same-name in your field/GY, also inspect opp Deck
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,99771)
	e1:SetTarget(c99771.target)
	e1:SetOperation(c99771.activate)
	c:RegisterEffect(e1)
	--② HOPT (shared with ①), in GY: shuffle this card into Deck; add 1 "Dogmarra" Ritual Monster + 1 other "Dogmarra" Spell/Trap from Deck to hand
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,99771)
	e2:SetCost(c99771.thcost)
	e2:SetTarget(c99771.thtg)
	e2:SetOperation(c99771.thop)
	c:RegisterEffect(e2)
end
function c99771.femfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c99771.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c99771.femfilter,tp,0,LOCATION_GRAVE,1,nil) end
end
function c99771.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c99771.femfilter),tp,0,LOCATION_GRAVE,1,1,nil)
	local tc=g:GetFirst()
	if not tc then return end
	local code=tc:GetCode()
	local copy=Era.StealOwnership(tp,tc)
	if not copy then return end
	Duel.SendtoGrave(copy,REASON_EFFECT)
	local hg=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
	if #hg>0 then
		Duel.ConfirmCards(tp,hg)
		Duel.ShuffleHand(1-tp)
	end
	local copies=Duel.GetMatchingGroupCount(Card.IsCode,tp,LOCATION_MZONE+LOCATION_GRAVE,0,nil,code)
	if copies>=2 then
		local dg=Duel.GetFieldGroup(tp,0,LOCATION_DECK)
		if #dg>0 then
			Duel.ConfirmCards(tp,dg)
			Duel.ShuffleDeck(1-tp)
		end
	end
	Era.Trigger(c,"inspect",copy,copies,c)
end
function c99771.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToDeckAsCost() end
	Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function c99771.ritfilter(c)
	return c:IsSetCard(SET_DOGMARRA) and c:IsType(TYPE_RITUAL) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function c99771.stfilter(c)
	return c:IsSetCard(SET_DOGMARRA) and c:IsType(TYPE_SPELL+TYPE_TRAP) and not c:IsCode(99771) and c:IsAbleToHand()
end
function c99771.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c99771.ritfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.IsExistingMatchingCard(c99771.stfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,2,tp,LOCATION_DECK)
end
function c99771.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g1=Duel.SelectMatchingCard(tp,c99771.ritfilter,tp,LOCATION_DECK,0,1,1,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g2=Duel.SelectMatchingCard(tp,c99771.stfilter,tp,LOCATION_DECK,0,1,1,nil)
	g1:Merge(g2)
	if #g1==2 then
		Duel.SendtoHand(g1,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g1)
	end
end
