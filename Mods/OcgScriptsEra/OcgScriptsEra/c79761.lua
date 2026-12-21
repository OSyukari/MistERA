-- Metal Invasion - Assault
local s,id=GetID()
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCategory(CATEGORY_DECKDES+CATEGORY_REMOVE)
	e:SetCountLimit(1,id)
	e:SetCost(s.cost)
	e:SetTarget(s.target)
	e:SetOperation(s.activate)
	c:RegisterEffect(e)
	Era.MIA.process(c,id)
end
function s.filter(c)
	return Era.MIA.darkMachine(c) and c:IsAbleToGraveAsCost()
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_HAND+LOCATION_DECK,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_HAND+LOCATION_DECK,0,1,1,nil)
	Duel.SendtoGrave(g,REASON_COST)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDiscardDeck(1-tp,3) end
	Duel.SetOperationInfo(0,CATEGORY_DECKDES,nil,0,1-tp,3)
end
function s.activate(e,tp)
	Era.MIA.suppressMove(e,tp,EVENT_TO_GRAVE)
	Duel.DiscardDeck(1-tp,3,REASON_EFFECT)
	Era.MIA.banishGrave(e,tp,true)
end
