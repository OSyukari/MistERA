--79870 堕落傭兵の詐欺契約 (Corrupted Mercenary's Fraudulent Contract)
local s,id=GetID()
local SET_CM=SET_CORRUPTED_MERCENARY or 0xe6c
function s.initial_effect(c)
	--① Activate (1/turn): optionally add 1 "Corrupted Mercenary" monster from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② End Phase penalty redirection is checked directly by 39620-39624 while this card is face-up in S/T Zone
	--③ "Corrupted Mercenary" monsters on the field cannot be destroyed by battle
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
	e3:SetRange(LOCATION_SZONE)
	e3:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e3:SetTarget(function(_,tc) return tc:IsSetCard(SET_CM) end)
	e3:SetValue(1)
	c:RegisterEffect(e3)
end

function s.thfilter(c)
	return c:IsSetCard(SET_CM) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function s.activate(e,tp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(s.thfilter,tp,LOCATION_DECK,0,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local sg=g:Select(tp,1,1,nil)
		if Duel.SendtoHand(sg,nil,REASON_EFFECT)>0 then
			Duel.ConfirmCards(1-tp,sg)
		end
	end
end
