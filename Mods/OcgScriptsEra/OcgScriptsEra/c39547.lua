-- Yougan's Young Flame (39547)
-- JP 39547_幼玩の幼火.ERB
local s,id=GetID()
local SET_YOUGAN=SET_YOUGAN or 0xe7d

function s.initial_effect(c)
	-- Maximum Summon: Send this card + 2 other "E.R.A" cards from hand to GY to Maximum Summon 139547, 139548, 139549 (cannot be chained to)
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_HAND)
	e0:SetCost(s.maxcost)
	e0:SetTarget(s.maxtg)
	e0:SetOperation(s.maxop)
	c:RegisterEffect(e0)
	-- ① During your Standby Phase, if this card is in your hand: Reveal this card (HOPT)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e1:SetCode(EVENT_PHASE+PHASE_STANDBY)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetCondition(function(e,tp) return Duel.GetTurnPlayer()==tp end)
	e1:SetOperation(s.revop)
	c:RegisterEffect(e1)
	-- ② If revealed by ① this turn, during your Main Phase: Add 1 random non-Female "E.R.A" Effect/Ritual Monster from Deck to hand, then shuffle 1 card from hand to Deck; if none, send this card to GY (HOPT)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,2))
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_TODECK+CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_HAND)
	e2:SetCountLimit(1,id+200000000)
	e2:SetCondition(function(e) return e:GetHandler():GetFlagEffect(id)>0 end)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end

function s.maxfilter(c)
	return Era.IsEraCard(c) and c:IsAbleToGraveAsCost()
end

function s.maxcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return c:IsAbleToGraveAsCost()
			and Duel.IsExistingMatchingCard(s.maxfilter,tp,LOCATION_HAND,0,2,c)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.maxfilter,tp,LOCATION_HAND,0,2,2,c)
	g:AddCard(c)
	Duel.SendtoGrave(g,REASON_COST)
end

function s.maxtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>=3 end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,3,tp,0)
	Duel.SetChainLimit(aux.FALSE)
end

function s.maxop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<3 then return end
	local core=Duel.CreateToken(tp,139547)
	local arm=Duel.CreateToken(tp,139548)
	local foot=Duel.CreateToken(tp,139549)
	if not (core and arm and foot) then return end
	Duel.SpecialSummonStep(arm,SUMMON_TYPE_SPECIAL,tp,tp,false,false,POS_FACEUP_DEFENSE)
	Duel.SpecialSummonStep(foot,SUMMON_TYPE_SPECIAL,tp,tp,false,false,POS_FACEUP_DEFENSE)
	Duel.SpecialSummonStep(core,SUMMON_TYPE_SPECIAL,tp,tp,false,false,POS_FACEUP_ATTACK)
	core:RegisterFlagEffect(139547,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CANNOT_DISABLE,1)
	Duel.SpecialSummonComplete()
end

function s.revop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and c:IsLocation(LOCATION_HAND) then
		Duel.ConfirmCards(1-tp,c)
		c:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,EFFECT_FLAG_CLIENT_HINT,1,0,aux.Stringid(id,1))
	end
end

function s.eramonfilter(c)
	return Era.IsEraCard(c) and c:IsType(TYPE_MONSTER)
end

function s.nonfemfilter(c)
	return Era.IsEraCard(c) and c:IsType(TYPE_MONSTER)
		and (c:IsType(TYPE_EFFECT) or c:IsType(TYPE_RITUAL))
		and not Era.IsFemale(c) and c:IsAbleToHand()
end

function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.eramonfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end

function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(s.nonfemfilter,tp,LOCATION_DECK,0,nil)
	if #g>0 then
		local tc=g:RandomSelect(tp,1):GetFirst()
		if tc and Duel.SendtoHand(tc,nil,REASON_EFFECT)>0 then
			Duel.ConfirmCards(1-tp,tc)
			if Duel.GetFieldGroupCount(tp,LOCATION_HAND,0)>0 then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
				local sg=Duel.SelectMatchingCard(tp,Card.IsAbleToDeck,tp,LOCATION_HAND,0,1,1,nil)
				if #sg>0 then
					Duel.SendtoDeck(sg,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
				end
			end
		end
	else
		if c:IsRelateToEffect(e) and c:IsLocation(LOCATION_HAND) then
			Duel.SendtoGrave(c,REASON_EFFECT)
		end
	end
end
