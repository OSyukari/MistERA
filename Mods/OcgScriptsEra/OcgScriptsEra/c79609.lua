--79609 心移りの尋問 (Interrogation of Change of Heart)
local s,id=GetID()
function s.initial_effect(c)
	--① OPT: Optionally send 1 "Change of Heart (ERA)" (79610) from hand/Deck to GY; move 1 female card from opponent's GY to your GY and look at opponent's hand (and Deck if 79610 was sent)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② OPT GY Ignition: banish self + 1 "Change of Heart (ERA)" (79610) from GY -> add 1 female card from your GY to hand
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCost(s.thcost)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end

function s.cohfilter(c)
	return c:IsCode(79610) and c:IsAbleToGrave()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Era.IsFemale,tp,0,LOCATION_GRAVE,1,nil) end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local sent=false
	local cg=Duel.GetMatchingGroup(s.cohfilter,tp,LOCATION_HAND+LOCATION_DECK,0,nil)
	if #cg>0 and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local sc=cg:Select(tp,1,1,nil)
		if Duel.SendtoGrave(sc,REASON_EFFECT)>0 then sent=true end
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Era.IsFemale),tp,0,LOCATION_GRAVE,1,1,nil):GetFirst()
	if not tc then return end
	local code=tc:GetOriginalCode()
	local origin,owner,gender=Era.CopyIdentity(tc)
	Duel.SendtoDeck(tc,nil,-2,REASON_EFFECT)
	local copy=Era.CreateCardCopy(tp,code,origin,owner,gender)
	if copy then
		Duel.SendtoGrave(copy,REASON_EFFECT)
		Era.Trigger(c,"interrogate",copy,sent and 1 or 0,c)
	end
	local hg=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
	if #hg>0 then Duel.ConfirmCards(tp,hg) end
	if sent then
		local dg=Duel.GetFieldGroup(tp,0,LOCATION_DECK)
		if #dg>0 then
			Duel.ConfirmCards(tp,dg)
			Duel.ShuffleDeck(1-tp)
		end
	end
end

function s.rmcoh(c)
	return c:IsCode(79610) and c:IsAbleToRemoveAsCost()
end
function s.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToRemoveAsCost()
		and Duel.IsExistingMatchingCard(s.rmcoh,tp,LOCATION_GRAVE,0,1,c) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,s.rmcoh,tp,LOCATION_GRAVE,0,1,1,c)
	g:AddCard(c)
	Duel.Remove(g,POS_FACEUP,REASON_COST)
end
function s.thfilter(c)
	return Era.IsFemale(c) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_GRAVE)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.thfilter),tp,LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
