local s,id,T=c79771,79771,Era.Tentacle
function s.initial_effect(c)
	T.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,s.investigate,s.ready)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_GRAVE)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetCategory(CATEGORY_REMOVE+CATEGORY_TOHAND)
	e:SetCountLimit(1,id)
	e:SetTarget(s.target)
	e:SetOperation(s.recover)
	c:RegisterEffect(e)
end
function s.filter(tc,e,tp) return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc) and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,tp) end
function s.ready(e,tp)
	return T.palace(tp) and Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and not Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil)
		and (Era.DuelistCode(1-tp)>0 or Duel.IsExistingMatchingCard(s.filter,tp,0,LOCATION_DECK,1,nil,e,1-tp))
end
function s.investigate(e,tp)
	local p=1-tp
	if Duel.GetLocationCount(p,LOCATION_MZONE)<=0 then return end
	local g=Duel.GetMatchingGroup(s.filter,tp,0,LOCATION_DECK,nil,e,p)
	if #g>0 and Duel.SpecialSummon(g:RandomSelect(tp,1),0,p,p,false,false,POS_FACEUP_ATTACK)>0 then return end
	local code=Era.DuelistCode(p)
	if code<=0 then return end
	local vines=Group.CreateGroup()
	for i=1,10 do vines:AddCard(Duel.CreateToken(tp,199700)) end
	Duel.SendtoGrave(vines,REASON_EFFECT)
	local tc=Duel.CreateToken(p,code)
	if Duel.SpecialSummonStep(tc,0,p,p,true,true,POS_FACEUP_ATTACK) then
		T.apply(e:GetHandler(),tc,EFFECT_DISABLE)
		T.apply(e:GetHandler(),tc,EFFECT_DISABLE_EFFECT)
		Duel.SpecialSummonComplete()
	end
end
function s.mat(tc) return Era.IsSeedbed(tc) and tc:IsAbleToRemove() end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsOnField() and s.mat(chkc) end
	if chk==0 then return e:GetHandler():IsAbleToHand() and Duel.IsExistingTarget(s.mat,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectTarget(tp,s.mat,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,1,0,0)
end
function s.recover(e,tp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)>0 and c:IsRelateToEffect(e) then
		Duel.SendtoHand(c,nil,REASON_EFFECT)
	end
end
