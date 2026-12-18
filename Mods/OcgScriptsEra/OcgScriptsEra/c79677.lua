--Live☆Win Jackpot (eraOCG2 79677)
local s,id=c79677,79677
function s.initial_effect(c)
	--① OPT: Toss 3 coins
	-- 3H: add up to 2 Live☆Win monsters from GY + draw 1
	-- 2H: add 1 Live☆Win monster from GY
	-- 1H: opp draws 1
	-- 0H: opp draws 2
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_COIN+CATEGORY_TOHAND+CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.tg)
	e1:SetOperation(s.op)
	c:RegisterEffect(e1)
end
function s.thfilter(c)
	return c:IsSetCard(SET_LIVE_WIN) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function s.tg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_COIN,nil,0,tp,3)
end
function s.op(e,tp,eg,ep,ev,re,r,rp)
	local heads=Era.LiveWinCoin(tp,3,e:GetHandler())
	if heads>=3 then
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.thfilter),tp,LOCATION_GRAVE,0,nil)
		if #g>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local sg=g:Select(tp,1,math.min(2,#g),nil)
			Duel.SendtoHand(sg,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,sg)
		end
		Duel.Draw(tp,1,REASON_EFFECT)
	elseif heads==2 then
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.thfilter),tp,LOCATION_GRAVE,0,nil)
		if #g>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local sg=g:Select(tp,1,1,nil)
			Duel.SendtoHand(sg,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,sg)
		end
	elseif heads==1 then
		Duel.Draw(1-tp,1,REASON_EFFECT)
	else
		Duel.Draw(1-tp,2,REASON_EFFECT)
	end
end
