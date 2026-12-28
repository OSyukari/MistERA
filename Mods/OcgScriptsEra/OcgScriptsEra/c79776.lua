--ドラグマーラの烙印 (Brand of Dogmarra)
function c79776.initial_effect(c)
	--① HOPT: SS 1 "Dogmarra Kama Token" (179776) to opponent's field in Attack Position, and add 1 "Dogmarra" monster from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOKEN+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,79776)
	e1:SetTarget(c79776.target)
	e1:SetOperation(c79776.activate)
	c:RegisterEffect(e1)
	--② Opponent's End Phase (HOPT), in GY: shuffle 1 "Dogmarra" Ritual Monster from GY into Deck; add this card to hand
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,79776+200000000)
	e2:SetCondition(c79776.thcon)
	e2:SetTarget(c79776.thtg)
	e2:SetOperation(c79776.thop)
	c:RegisterEffect(e2)
end
function c79776.thfilter(c)
	return c:IsSetCard(SET_DOGMARRA) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function c79776.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,179776,SET_DOGMARRA,TYPES_TOKEN_MONSTER,1500,1500,4,RACE_SPELLCASTER,ATTRIBUTE_LIGHT,POS_FACEUP_ATTACK,1-tp)
		and Duel.IsExistingMatchingCard(c79776.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOKEN,nil,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,0)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function c79776.activate(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,179776,SET_DOGMARRA,TYPES_TOKEN_MONSTER,1500,1500,4,RACE_SPELLCASTER,ATTRIBUTE_LIGHT,POS_FACEUP_ATTACK,1-tp) then
		local token=Duel.CreateToken(tp,179776)
		if Duel.SpecialSummon(token,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local g=Duel.SelectMatchingCard(tp,c79776.thfilter,tp,LOCATION_DECK,0,1,1,nil)
			if #g>0 then
				Duel.SendtoHand(g,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,g)
			end
		end
	end
end
function c79776.thcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==1-tp
end
function c79776.ritfilter(c)
	return c:IsSetCard(SET_DOGMARRA) and c:IsType(TYPE_RITUAL) and c:IsType(TYPE_MONSTER) and c:IsAbleToDeck()
end
function c79776.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToHand()
		and Duel.IsExistingMatchingCard(c79776.ritfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,c,1,0,0)
end
function c79776.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c79776.ritfilter),tp,LOCATION_GRAVE,0,1,1,nil)
	if #g>0 and Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 and c:IsRelateToEffect(e) then
		Duel.SendtoHand(c,nil,REASON_EFFECT)
	end
end
