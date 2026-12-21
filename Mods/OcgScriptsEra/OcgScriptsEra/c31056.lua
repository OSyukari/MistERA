--グレイラブドル・スライムエッグ (Gray Love Doll Slime Egg)
local s,id=GetID()
local sources=LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE
local bounce=LOCATION_ONFIELD+LOCATION_GRAVE
function s.initial_effect(c)
	local nt=Effect.CreateEffect(c)
	nt:SetType(EFFECT_TYPE_SINGLE)
	nt:SetCode(EFFECT_NONTUNER)
	c:RegisterEffect(nt)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_HAND)
	e:SetCountLimit(1,id)
	e:SetCategory(CATEGORY_TODECK+CATEGORY_SPECIAL_SUMMON)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return not e:GetHandler():IsPublic() end
		Duel.ConfirmCards(1-tp,e:GetHandler())
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.doll,tp,LOCATION_HAND,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_HAND)
	end)
	e:SetOperation(s.summon)
	c:RegisterEffect(e)
	local b=Effect.CreateEffect(c)
	b:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	b:SetProperty(EFFECT_FLAG_DELAY)
	b:SetCode(EVENT_TO_GRAVE)
	b:SetCountLimit(1,id+100000)
	b:SetCategory(CATEGORY_TOHAND)
	b:SetCondition(function(e) return e:GetHandler():IsReason(REASON_DESTROY) end)
	b:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToHand,tp,bounce,bounce,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,PLAYER_ALL,bounce)
	end)
	b:SetOperation(function(e,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RTOHAND)
		local g=Duel.SelectMatchingCard(tp,Card.IsAbleToHand,tp,bounce,bounce,1,1,nil)
		if #g>0 then Duel.SendtoHand(g,nil,REASON_EFFECT) end
	end)
	c:RegisterEffect(b)
end
function s.doll(c)
	return c:IsSetCard(SET_GRAY_LOVE_DOLL) and c:IsAbleToDeck()
end
function s.graydle(c,e,tp)
	return not c:IsCode(id) and c:IsSetCard(SET_GRAYDLE) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.summon(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,s.doll,tp,LOCATION_HAND,0,1,1,nil)
	if #g==0 or Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0
		or not g:GetFirst():IsLocation(LOCATION_DECK) then return end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.graydle,tp,sources,0,1,nil,e,tp)
		and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Duel.BreakEffect()
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sg=Duel.SelectMatchingCard(tp,s.graydle,tp,sources,0,1,1,nil,e,tp)
		Duel.SpecialSummon(sg,0,tp,tp,false,false,POS_FACEUP)
	end
end
