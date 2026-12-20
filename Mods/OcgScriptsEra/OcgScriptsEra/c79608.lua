--79608 悪夢の調教部屋 (Nightmare Training Room)
local s,id=GetID()
function s.initial_effect(c)
	--① Activate (OPT): optionally add 1 "E.R.A" Spell from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② Continuous: whenever opponent takes damage, fire training_room pleasure damage (capped at 1980+dam/100 unless you control 59880 Nightmare Trainer)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_DAMAGE)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCondition(s.damcon)
	e2:SetOperation(s.damop)
	c:RegisterEffect(e2)
end

function s.thfilter(c)
	return Era.IsEraCard(c) and c:IsType(TYPE_SPELL) and c:IsAbleToHand()
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(s.thfilter,tp,LOCATION_DECK,0,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local sg=g:Select(tp,1,1,nil)
		Duel.SendtoHand(sg,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,sg)
	end
end

function s.damcon(e,tp,eg,ep,ev,re,r,rp)
	return ep==1-tp and ev>0
end
function s.trainerfilter(c)
	return c:IsFaceup() and c:IsCode(59880)
end
function s.damop(e,tp,eg,ep,ev,re,r,rp)
	local dam=math.max(100,ev)
	local hasTrainer=Duel.IsExistingMatchingCard(s.trainerfilter,tp,LOCATION_MZONE,0,1,nil)
	if not hasTrainer and dam>2000 then
		dam=1980+math.floor(dam/100)
	end
	if dam>40000 then
		dam=39600+math.floor(dam/100)
	end
	Era.Trigger(e:GetHandler(),"training_room",nil,dam,e:GetHandler())
end
