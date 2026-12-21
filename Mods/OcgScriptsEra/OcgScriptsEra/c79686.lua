-- Treat Pusher
function c79686.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCategory(CATEGORY_SEARCH+CATEGORY_TOHAND)
	e:SetCountLimit(1,79686+EFFECT_COUNT_CODE_OATH)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(c79686.filter,tp,LOCATION_DECK,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	end)
	e:SetOperation(function(e,tp)
		if Era.Sugar.search(tp,LOCATION_DECK,c79686.filter) and Duel.GetLP(1-tp)>=20000 then
			Era.Sugar.search(tp,LOCATION_DECK+LOCATION_GRAVE,aux.FilterBoolFunction(Card.IsCode,79685))
		end
	end)
	c:RegisterEffect(e)
end
function c79686.filter(c)
	return Era.Sugar.treat(c) and c:IsAbleToHand()
end
