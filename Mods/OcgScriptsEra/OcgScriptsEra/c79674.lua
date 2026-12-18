--Live☆Win Channel 777 (eraOCG2 79674)
local s,id=c79674,79674
function s.initial_effect(c)
	c:EnableCounterPermit(COUNTER_CHIP)
	c:SetCounterLimit(COUNTER_CHIP,12)
	--① On Activation: place 1 Chip Counter; then if you control no monsters, optionally add 1 Lv<=4 Live☆Win monster from Deck/GY
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_COUNTER+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② Each time a Live☆Win or Evil★Win monster(s) is Normal/Special Summoned to your field, place that many Chip Counters (max 12)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetRange(LOCATION_FZONE)
	e2:SetOperation(s.ctop_sum)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	--③ Each time you activate another Live☆Win Spell Card, place 1 Chip Counter (max 12); coin/dice handled by Era.LiveWinCoin/Dice
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EVENT_CHAINING)
	e3:SetRange(LOCATION_FZONE)
	e3:SetCondition(s.ctcon_sp)
	e3:SetOperation(s.ctop_sp)
	c:RegisterEffect(e3)
	--④ OPT: Remove 3 Chip Counters -> add 1 "Live☆Win Easy Win" (79679) from Deck to hand
	local e4=Effect.CreateEffect(c)
	e4:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e4:SetType(EFFECT_TYPE_IGNITION)
	e4:SetRange(LOCATION_FZONE)
	e4:SetCountLimit(1,id)
	e4:SetCost(s.thcost)
	e4:SetTarget(s.thtg)
	e4:SetOperation(s.thop)
	c:RegisterEffect(e4)
end
function s.thfilter1(c)
	return c:IsSetCard(SET_LIVE_WIN) and c:IsType(TYPE_MONSTER) and c:IsLevelBelow(4) and c:IsAbleToHand()
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Era.AddChannel777Chip(tp,1)
	if Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==0 then
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.thfilter1),tp,LOCATION_DECK+LOCATION_GRAVE,0,nil)
		if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local sg=g:Select(tp,1,1,nil)
			Duel.SendtoHand(sg,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,sg)
		end
	end
end
function s.sumfilter(c,tp)
	return c:IsFaceup() and c:IsControler(tp) and (c:IsSetCard(SET_LIVE_WIN) or c:IsSetCard(SET_EVIL_WIN))
end
function s.ctop_sum(e,tp,eg,ep,ev,re,r,rp)
	local ct=eg:FilterCount(s.sumfilter,nil,tp)
	if ct>0 then
		Era.AddChannel777Chip(tp,ct)
	end
end
function s.ctcon_sp(e,tp,eg,ep,ev,re,r,rp)
	local rc=re:GetHandler()
	return rp==tp and re:IsHasType(EFFECT_TYPE_ACTIVATE) and re:IsActiveType(TYPE_SPELL)
		and rc:IsSetCard(SET_LIVE_WIN) and rc~=e:GetHandler()
end
function s.ctop_sp(e,tp,eg,ep,ev,re,r,rp)
	Era.AddChannel777Chip(tp,1)
end
function s.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsCanRemoveCounter(tp,COUNTER_CHIP,3,REASON_COST) end
	e:GetHandler():RemoveCounter(tp,COUNTER_CHIP,3,REASON_COST)
end
function s.thfilter2(c)
	return c:IsCode(79679) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter2,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter2,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
