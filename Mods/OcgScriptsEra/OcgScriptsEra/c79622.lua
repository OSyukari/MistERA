--79622 闇の奴隷市場 (Dark Slave Market)
local s,id=GetID()
function s.initial_effect(c)
	--① OPT: Add up to 2 female monsters with different names from either GY to hand, then lose LP equal to their combined Levels x 300
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.thfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,PLAYER_ALL,LOCATION_GRAVE)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.thfilter),tp,LOCATION_GRAVE,LOCATION_GRAVE,nil)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local sg=g:SelectSubGroup(tp,aux.dncheck,false,1,2)
	if sg and #sg>0 and Duel.SendtoHand(sg,tp,REASON_EFFECT)>0 then
		Duel.ConfirmCards(1-tp,sg)
		local lv=0
		for tc in aux.Next(sg) do
			if tc:IsLocation(LOCATION_HAND) then
				lv=lv+math.max(0,tc:GetOriginalLevel())
			end
		end
		if lv>0 then
			Duel.SetLP(tp,math.max(0,Duel.GetLP(tp)-lv*300))
		end
		Era.Trigger(e:GetHandler(),"market",sg,lv,e:GetHandler())
	end
end
