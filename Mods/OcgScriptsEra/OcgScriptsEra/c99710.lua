--触手姫の淫画
local s,id=GetID()
function s.initial_effect(c)
	Era.PaintingActivation(c,id,ATTRIBUTE_DARK,2,700,true)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,1))
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_MZONE)
	e:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e:SetCountLimit(1,id+100000)
	e:SetCost(s.cost)
	e:SetTarget(s.target)
	e:SetOperation(s.search)
	c:RegisterEffect(e)
end
function s.seedbed(tc)
	return Era.IsSeedbed(tc) and tc:IsAbleToGraveAsCost()
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>=0
		and Duel.IsExistingMatchingCard(s.seedbed,tp,LOCATION_SZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	Duel.SendtoGrave(Duel.SelectMatchingCard(tp,s.seedbed,tp,LOCATION_SZONE,0,1,1,nil),REASON_COST)
end
function s.painting(tc)
	-- ERB 分割 lists the six Paintings with monster forms, including the four outside this pack.
	return tc:IsSetCard(SET_ERA_PAINTING) and tc:IsType(TYPE_SPELL+TYPE_TRAP)
		and not tc:IsCode(79701,79702,79703,79704,79705,99710) and tc:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsCanBePlacedOnField(tp)
		and Duel.IsExistingMatchingCard(s.painting,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.search(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0
		or not Duel.MoveToField(c,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.painting,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
end
